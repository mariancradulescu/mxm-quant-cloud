// MXM Val 4 / Stream W4-A Verification Suite:
//   1. Dynamic runtime capital across 150, 200, 300, 500, 1000, 2500 EUR (zero hardcoded 300m in LiveOperational).
//   2. OnBar + HorizonExit stateless BarsHeld reconstruction via CleanSlateOrderLabel + DryRunExecutionGateway (0 real orders).
//   3. clean-slate-replay CLI determinism & dynamic equity parity.
//   4. R2-m1 MarketHoursSchedule closed-session/holiday exemption vs mid-session INTERNAL_BAR_GAP fail-closed.
//   5. R2-m2 2-hop FX conversion (Quote -> USD -> EUR) in resolver, planner, and conservative MFE peak reconstruction.
//   6. CleanSlateFitnessEvaluator OWNER alignment (DD < 30%, NET profit > 0, HARD21 cadence/recurrence, anti-spike).
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

public static class Val4W4aRuntimeAndFitnessChecks
{
    public static void Run(Action<bool, string> check)
    {
        TestDynamicRuntimeCapitalAcrossEquities(check);
        TestStatelessHorizonExitAndDryRunGateway(check);
        TestCleanSlateReplayCliDeterminism(check);
        TestR2m1MarketHoursGapExemptionVsMidSessionGap(check);
        TestR2m2TwoHopUsdFxConversionAndFailClosed(check);
        TestCleanSlateFitnessEvaluatorOwnerAlignment(check);
        TestR1RemediationsB1M1M2M3m1m2m3(check);
    }

    private static void TestR1RemediationsB1M1M2M3m1m2m3(Action<bool, string> check)
    {
        // R1-B1: Position with forwarded Label triggers HorizonExit AND blocks duplicate entry via ExistingOpenPositionLabels
        var friEntry = new DateTimeOffset(2025, 10, 10, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var r1Label = CleanSlateOrderLabel.Format(3, "EURUSD", 1, friEntry);
        var posWithLabel = new CloudBrokerOpenPositionRaw(
            PositionId: "POS-R1B1", Symbol: "EURUSD", Factor: "EURUSD", Family: "CLEAN_SLATE",
            Direction: 1, VolumeUnits: 1_000m, EntryTimeUtcMs: friEntry, EntryPrice: 1.1000m, StopPrice: 1.0950m,
            AdverseSlippagePrice: 0.0001m, EurPerUnitPerPrice: 0.90m, GapFractionQ99: 0.01m, CanCrossClose: false,
            EntryCostEur: 0.03m, CloseCostEur: 0.03m, MinimumCommissionEur: 0.01m, SwapPerDayPerUnitEur: 0.00001m,
            MarginEur: 33.3m, FloatingNetProfitEur: 2.0m, BarsHeld: 0, Label: r1Label);
        var posNullLabel = posWithLabel with { Label = null };

        // R1-M1: Friday 20:00 UTC -> Monday 01:00 UTC (53 wall-clock hours, but ONLY 3 real H1 bars: Fri 21:00, Sun 23:00/Mon 00:00, Mon 01:00!)
        var mon00 = new DateTimeOffset(2025, 10, 13, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var mon01 = new DateTimeOffset(2025, 10, 13, 1, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var fri21 = new DateTimeOffset(2025, 10, 10, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var realH1Bars = new long[] { friEntry, fri21, mon00, mon01 };

        // Canonical timeframe period resolver never uses raw 51h Monday delta
        check(CleanSlateOrderLabel.ResolveCanonicalTimeFramePeriodMs("Hour") == 3_600_000L &&
              CleanSlateOrderLabel.ResolveCanonicalTimeFramePeriodMs("Minute5") == 300_000L,
            "W4A-R1-M1: Canonical TimeFrame period resolver returns exact H1=3600s and M5=300s");

        // Real closed bar count across weekend: Fri 20:00 -> Mon 01:00 has exactly 3 real H1 bars (NOT 53!)
        var realCount = CleanSlateOrderLabel.ComputeBarsHeldFromClosedBarTimes(friEntry, mon01, realH1Bars);
        check(realCount == 3, $"W4A-R1-M1: Real closed H1 bar count Fri 20:00->Mon 01:00 is 3 (got {realCount})");

        // MarketHours-aware count without bar series ALSO excludes weekend (Fri 21:00, Sun 22:00, Sun 23:00, Mon 00:00, Mon 01:00 = 5 bars, NOT 53!)
        var marketAwareCount = CleanSlateOrderLabel.ComputeBarsHeld(friEntry, mon01, 3_600_000L);
        check(marketAwareCount == 5 && marketAwareCount < 24,
            $"W4A-R1-M1: MarketHours-aware BarsHeld across weekend excludes ~48h closure (got {marketAwareCount}, NOT 53)");

        // Position with Horizon=24 MUST NOT exit prematurely on Monday 01:00 UTC!
        var labelH24 = CleanSlateOrderLabel.Format(24, "EURUSD", 1, friEntry);
        var posH24 = posWithLabel with { Label = labelH24 };
        var noPrematureExit = CleanSlateCloudStatelessAdapter.ComputeHorizonExitIntents(
            mon01, 3_600_000L, new[] { posH24 },
            closedBarOpenTimesBySymbol: new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal) { ["EURUSD"] = realH1Bars });
        check(noPrematureExit.Count == 0, "W4A-R1-M1: Horizon=24 does NOT trigger premature exit across weekend on Mon 01:00");

        // Position with Horizon=3 and Label DOES trigger exit at real bar 3, while null Label emits 0 (proving R1-B1 forwarding necessity)
        var exitWithLabel = CleanSlateCloudStatelessAdapter.ComputeHorizonExitIntents(
            mon01, 3_600_000L, new[] { posWithLabel },
            closedBarOpenTimesBySymbol: new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal) { ["EURUSD"] = realH1Bars });
        var exitWithoutLabel = CleanSlateCloudStatelessAdapter.ComputeHorizonExitIntents(
            mon01, 3_600_000L, new[] { posNullLabel },
            closedBarOpenTimesBySymbol: new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal) { ["EURUSD"] = realH1Bars });
        check(exitWithLabel.Count == 1 && exitWithLabel[0].BarsHeld == 3 && exitWithoutLabel.Count == 0,
            "W4A-R1-B1: Forwarded Position.Label drives stateless HorizonExit (3 real bars) and null Label is ignored");

        // R1-B1 + R1-m1: Open position label deduplication + per-symbol pre-flight isolation (chart EURUSD open, closing GBPUSD closed)
        var gw = new DryRunExecutionGateway();
        var eurCtx = new CloudExecutionPreFlightContext(
            true, true, 1_000m, 1_000m, 50_000m, 0.0005m,
            new[] { r1Label }, Array.Empty<string>(), Array.Empty<string>(), new[] { "POS-R1B1", "POS-GBP" });
        var gbpClosedCtx = eurCtx with { MarketHoursIsOpened = false };

        var dupOpen = gw.SubmitEntry(
            new CloudEntryExecutionRequest(mon01, "EURUSD", 1, 1_000m, 1.1000m, 1.0950m, 3, r1Label, "ADMITTED"),
            eurCtx);
        check(!dupOpen.PreFlightPassed && dupOpen.Reason == "PREFLIGHT_DUPLICATE_LABEL",
            "W4A-R1-B1: ExistingOpenPositionLabels blocks duplicate entry on same idempotent label");

        var gbpCloseReject = gw.SubmitClose(
            new CloudCloseExecutionRequest(mon01, "POS-GBP", "GBPUSD", 1_000m, "FLOOR_GUARD"),
            gbpClosedCtx);
        check(!gbpCloseReject.PreFlightPassed && gbpCloseReject.Reason == "PREFLIGHT_MARKET_CLOSED",
            "W4A-R1-m1: Per-symbol pre-flight rejects close on closed target symbol GBPUSD even when chart EURUSD is open");

        // R1-M2: 100% win-rate (LosingTrades == 0, WinningTrades == 21, ProfitFactor == +Infinity) MUST be SearchEligible when HARD21 is met!
        var allWinWeekStart = new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(); // Monday UTC
        var allWinTrades = new List<CleanSlateFitnessTradePoint>(21);
        for (var i = 0; i < 21; i++)
            allWinTrades.Add(new CleanSlateFitnessTradePoint(allWinWeekStart + ((i + 1) * 3_600_000L), 5m, "EURUSD", $"AW-{i}"));
        var allWin = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 105m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.02m, MaxBalanceDrawdownFraction: 0.01m,
            TotalTrades: 21, WinningTrades: 21, LosingTrades: 0, ProfitFactor: double.PositiveInfinity,
            ClosedTrades: allWinTrades));
        check(allWin.SearchEligible && allWin.Score > 0d && double.IsFinite(allWin.Score) && allWin.Hard21AllEligibleWeeksMet,
            $"W4A-R1-M2: 100% win-rate with PF=+Infinity and HARD21 met is SearchEligible with finite positive score ({allWin.Score:F2})");

        // Inconsistent +Infinity (with losing trades > 0), NaN, and -Infinity MUST still be rejected!
        var badInf = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 100m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.02m, MaxBalanceDrawdownFraction: 0.01m,
            TotalTrades: 10, WinningTrades: 8, LosingTrades: 2, ProfitFactor: double.PositiveInfinity));
        var nanPf = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 100m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.02m, MaxBalanceDrawdownFraction: 0.01m,
            TotalTrades: 10, WinningTrades: 10, LosingTrades: 0, ProfitFactor: double.NaN));
        var negInfPf = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 100m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.02m, MaxBalanceDrawdownFraction: 0.01m,
            TotalTrades: 10, WinningTrades: 10, LosingTrades: 0, ProfitFactor: double.NegativeInfinity));
        check(!badInf.SearchEligible && !nanPf.SearchEligible && !negInfPf.SearchEligible,
            "W4A-R1-M2: Inconsistent +Infinity, NaN, and -Infinity ProfitFactor are strictly disqualified");

        // R1-M3: Null args guard, extreme double (no OverflowException), and negative DD NOT masked to 0m!
        var nullArgs = CleanSlateFitnessEvaluator.RejectNullArgs();
        check(!nullArgs.SearchEligible && nullArgs.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              nullArgs.Rejections.Contains("NULL_FITNESS_ARGS"),
            "W4A-R1-M3: Null GetFitnessArgs returns fail-closed disqualified receipt without throwing");

        var extremeDouble = CleanSlateFitnessEvaluator.EvaluateFromRawDoubles(
            netProfit: 1e300d, terminalEquity: 1e300d, fallbackAccountBalance: 300d,
            maxEquityDrawdownPct: 5d, maxBalanceDrawdownPct: 5d,
            totalTrades: 10d, winningTrades: 7d, losingTrades: 3d, profitFactor: 2.0d);
        check(!extremeDouble.SearchEligible && extremeDouble.Rejections.Contains("NON_FINITE_OR_OVERFLOW_FITNESS_INPUT"),
            "W4A-R1-M3: Extreme double (1e300) fails closed without OverflowException");

        var negDd = CleanSlateFitnessEvaluator.EvaluateFromRawDoubles(
            netProfit: 60m > 0 ? 60d : 60d, terminalEquity: 360d, fallbackAccountBalance: 300d,
            maxEquityDrawdownPct: -5.0d, maxBalanceDrawdownPct: 2.0d,
            totalTrades: 10d, winningTrades: 7d, losingTrades: 3d, profitFactor: 2.0d);
        check(!negDd.SearchEligible && negDd.Rejections.Contains("NEGATIVE_DRAWDOWN_INPUT"),
            "W4A-R1-M3: Negative drawdown (-5%) is NOT masked to 0m and fails closed with NEGATIVE_DRAWDOWN_INPUT");

        // R1-m2 (Witness W13): Extreme timestamp span in ClosedTrades fails closed without silent int overflow or OOM
        var w13Trades = new[]
        {
            new CleanSlateFitnessTradePoint(0L, 40m),
            new CleanSlateFitnessTradePoint(long.MaxValue - 1_000L, 40m),
            new CleanSlateFitnessTradePoint(long.MaxValue, 40m),
        };
        var w13Res = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 120m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 3, WinningTrades: 3, LosingTrades: 0, ProfitFactor: double.PositiveInfinity,
            ClosedTrades: w13Trades));
        check(!w13Res.SearchEligible && w13Res.Rejections.Contains("INVALID_TRADE_TIMESTAMP_SPAN"),
            "W4A-R1-m2 (W13): Extreme ClosedTrades timestamp span fails closed without int overflow or OOM");
    }


    private static void TestDynamicRuntimeCapitalAcrossEquities(Action<bool, string> check)
    {
        decimal[] capitals = [150m, 200m, 300m, 500m, 1_000m, 2_500m];

        foreach (var cap in capitals)
        {
            var adapter = new CleanSlateCloudStatelessAdapter(
                CleanSlateCloudConfig.CreateLiveOperational($"TEST_DYN_{cap}"));
            var ledger = new CloudBrokerLedgerSnapshot(
                AccountBinding: "TEST_ACC",
                Currency: "EUR",
                CapturedAtUtcMs: 1_760_000_000_000L,
                BalanceEur: cap,
                EquityEur: cap,
                MarginEur: 0m,
                FreeMarginEur: cap,
                CashFlows: Array.Empty<CloudBrokerCashFlowRaw>(),
                ClosedDeals: Array.Empty<CloudBrokerDealRaw>(),
                OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());

            var startup = adapter.ReconstructFromBrokerLedger(
                ledger,
                currentBars: new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal),
                historicalCoverage: new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal),
                requireHistoricalPeakCoverage: true);

            check(startup.State == CloudStatelessOperationalState.Operational && startup.CanOpenNewRisk,
                $"W4A-P1: LiveOperational starts cleanly at dynamic capital {cap} EUR");
            check(startup.PeakSnapshot.EffectivePeakEquityEur == cap,
                $"W4A-P1: Peak equity tracks exact dynamic capital {cap} EUR (got {startup.PeakSnapshot.EffectivePeakEquityEur})");
            check(Math.Abs(startup.PeakSnapshot.FloorEur - (cap * 0.72m)) < 0.01m,
                $"W4A-P1: Floor tracks exact 72% of dynamic capital {cap} EUR (got {startup.PeakSnapshot.FloorEur})");

            // Dynamic symbol eligibility: EURUSD (minVol=1000, marginPerUnit=0.0333 -> 33.3 EUR margin)
            // vs XAUUSD-like heavy contract (minVol=1, marginPerUnit=220 EUR -> 220 EUR margin).
            var fxQuote = new CloudBarQuote(
                TimestampUtcMs: 1_760_000_000_000L, Symbol: "EURUSD", AssetClass: "FX", Factor: "EURUSD", Family: "CLEAN_SLATE",
                Bid: 1.1000m, Ask: 1.1001m, High: 1.1005m, Low: 1.0995m,
                EurPerUnitPerPrice: 0.90m, MarginPerUnitEur: 0.0333m,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.01m, CanCrossClose: false,
                MinVolumeUnits: 1_000m, VolumeStepUnits: 1_000m, MaxVolumeUnits: 100_000m,
                CostBps: 2.0d, ObservedMarketPrice: 1.10005m, MinimumCommissionEur: 0.01m, SwapPerDayPerUnitEur: 0.00001m);

            var heavyQuote = fxQuote with
            {
                Symbol = "XAUUSD_HEAVY",
                MinVolumeUnits = 1m,
                VolumeStepUnits = 1m,
                MarginPerUnitEur = 220m,
            };

            var fxElig = adapter.EvaluateDynamicSymbolEligibility(fxQuote, cap, cap);
            var heavyElig = adapter.EvaluateDynamicSymbolEligibility(heavyQuote, cap, cap);

            check(fxElig.IsEligible, $"W4A-P1: EURUSD eligible at {cap} EUR");
            var expectedHeavyEligible = 220m <= (cap * NativeContinuousRiskAllocator.MarginCapFraction);
            check(heavyElig.IsEligible == expectedHeavyEligible,
                $"W4A-P1: Heavy symbol (220 EUR margin) eligibility at {cap} EUR is dynamically {expectedHeavyEligible} (got {heavyElig.IsEligible}, reason={heavyElig.Reason})");
        }

        // HistoricalQualification must remain strictly locked to canonical 300 EUR benchmark.
        var histReject = false;
        try
        {
            _ = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.HistoricalQualification, 150m, "HIST_TEST");
        }
        catch (ArgumentException)
        {
            histReject = true;
        }
        check(histReject, "W4A-P1: HistoricalQualification still rejects non-300 EUR initial capital (OWNER_SPEC preserved)");
    }

    private static void TestStatelessHorizonExitAndDryRunGateway(Action<bool, string> check)
    {
        const long entryTs = 1_760_000_000_000L;
        const long barPeriodMs = 300_000L; // M5

        // 1. CleanSlateOrderLabel round-trip and malformed rejection
        var label = CleanSlateOrderLabel.Format(4, "EURUSD", 1, entryTs);
        check(CleanSlateOrderLabel.TryParse(label, out var parsed) && parsed is not null &&
              parsed.HorizonBars == 4 && parsed.Symbol == "EURUSD" && parsed.Direction == 1 && parsed.SignalTimestampUtcMs == entryTs,
            $"W4A-P2.1: CleanSlateOrderLabel round-trip exact ({label})");
        check(!CleanSlateOrderLabel.TryParse("INVALID/LABEL", out _),
            "W4A-P2.1: Malformed label rejected");

        // 2. Stateless HorizonExit reconstruction across simulated stop/restart (ZERO LocalStorage)
        var openPos = new CloudBrokerOpenPositionRaw(
            PositionId: "POS-42",
            Symbol: "EURUSD",
            Factor: "EURUSD",
            Family: "CLEAN_SLATE",
            Direction: 1,
            VolumeUnits: 1_000m,
            EntryTimeUtcMs: entryTs,
            EntryPrice: 1.1000m,
            StopPrice: 1.0950m,
            AdverseSlippagePrice: 0.0001m,
            EurPerUnitPerPrice: 0.90m,
            GapFractionQ99: 0.01m,
            CanCrossClose: false,
            EntryCostEur: 0.03m,
            CloseCostEur: 0.03m,
            MinimumCommissionEur: 0.01m,
            SwapPerDayPerUnitEur: 0.00001m,
            MarginEur: 33.3m,
            FloatingNetProfitEur: 1.5m,
            BarsHeld: 0,
            Label: label);

        var exitsAtBar3 = CleanSlateCloudStatelessAdapter.ComputeHorizonExitIntents(
            entryTs + (3 * barPeriodMs), barPeriodMs, new[] { openPos });
        check(exitsAtBar3.Count == 0, "W4A-P1.1: BarsHeld=3 < Horizon=4 emits 0 HorizonExit intents");

        var exitsAtBar4 = CleanSlateCloudStatelessAdapter.ComputeHorizonExitIntents(
            entryTs + (4 * barPeriodMs), barPeriodMs, new[] { openPos });
        check(exitsAtBar4.Count == 1 && exitsAtBar4[0].PositionId == "POS-42" && exitsAtBar4[0].BarsHeld == 4 && exitsAtBar4[0].Reason == "HORIZON_EXIT",
            "W4A-P1.1: BarsHeld=4 >= Horizon=4 emits deterministic stateless HORIZON_EXIT after restart");

        // 3. Causal warmup sets IsMhTsrWarmedUp without lookahead
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("WARMUP_TEST"));
        check(!adapter.IsMhTsrWarmedUp, "W4A-P1.1: IsMhTsrWarmedUp initially false");
        var warmupQuote = new CloudBarQuote(
            TimestampUtcMs: entryTs - barPeriodMs, Symbol: "EURUSD", AssetClass: "FX", Factor: "EURUSD", Family: "CLEAN_SLATE",
            Bid: 1.1000m, Ask: 1.1001m, High: 1.1005m, Low: 1.0995m,
            EurPerUnitPerPrice: 0.90m, MarginPerUnitEur: 0.0333m,
            EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
            AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.01m, CanCrossClose: false,
            MinVolumeUnits: 1_000m, VolumeStepUnits: 1_000m, MaxVolumeUnits: 100_000m,
            CostBps: 2.0d, ObservedMarketPrice: 1.10005m);
        var warmed = adapter.WarmupClosedBars(new[] { (entryTs - barPeriodMs, (IReadOnlyList<CloudBarQuote>)new[] { warmupQuote }) });
        check(warmed == 1 && adapter.IsMhTsrWarmedUp, "W4A-P1.1: Causal WarmupClosedBars marks adapter warmed up");

        // 4. DryRunExecutionGateway pre-flight, idempotency, and ZERO real orders
        var gw = new DryRunExecutionGateway();
        check(!gw.IsLiveExecutionEnabled, "W4A-P2.1: DryRunExecutionGateway.IsLiveExecutionEnabled == false");

        var baseCtx = new CloudExecutionPreFlightContext(
            IsTradingEnabled: true,
            MarketHoursIsOpened: true,
            MinVolumeUnits: 1_000m,
            VolumeStepUnits: 1_000m,
            MaxVolumeUnits: 50_000m,
            MinStopLossDistancePrice: 0.0005m,
            ExistingOpenPositionLabels: Array.Empty<string>(),
            ExistingPendingOrderLabels: Array.Empty<string>(),
            ExistingHistoryLabels: Array.Empty<string>(),
            OpenPositionIds: new[] { "POS-42" },
            FillRevalidation: new CleanSlateFillRevalidationRequest(
                Symbol: "EURUSD", Factor: "FX_USD", Direction: 1, VolumeUnits: 2_000m,
                DecisionEntryPrice: 1.1000m, StopPrice: 1.0950m, DecisionSpreadPrice: 0.0002m,
                CurrentBid: 1.0998m, CurrentAsk: 1.1000m, EurPerUnitPerPrice: 0.90m,
                AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                MinimumCommissionEur: 0.01m, EstimatedSwapPerUnitEur: 0m,
                PnlConversionFeeRate: 0.005m, IsEurQuoted: false,
                ExpectedGrossPerUnitEur: 0.0050m,
                CurrentEquityEur: 1_000m, EffectivePeakEquityEur: 1_000m,
                CurrentUsedMarginEur: 0m, CurrentFreeMarginEur: 1_000m,
                RequiredMarginForOrderEur: 66m,
                HeldPendingWorstCaseEur: 0m, ExistingFactorWorstCaseEur: 0m));

        var req = new CloudEntryExecutionRequest(
            TimestampUtcMs: entryTs, Symbol: "EURUSD", Direction: 1,
            RequestedVolumeUnits: 2_750m, EntryPrice: 1.1000m, StopPrice: 1.0950m,
            HorizonBars: 4, Label: label, Reason: "ADMITTED");

        var rDisabled = gw.SubmitEntry(req, baseCtx with { IsTradingEnabled = false });
        check(!rDisabled.PreFlightPassed && !rDisabled.OrderTransmitted && rDisabled.Reason == "PREFLIGHT_TRADING_DISABLED",
            "W4A-P2.1: DryRun rejects when IsTradingEnabled=false");

        var rClosed = gw.SubmitEntry(req, baseCtx with { MarketHoursIsOpened = false });
        check(!rClosed.PreFlightPassed && !rClosed.OrderTransmitted && rClosed.Reason == "PREFLIGHT_MARKET_CLOSED",
            "W4A-P2.1: DryRun rejects when MarketHours closed");

        var rLowVol = gw.SubmitEntry(req with { RequestedVolumeUnits = 500m }, baseCtx);
        check(!rLowVol.PreFlightPassed && !rLowVol.OrderTransmitted && rLowVol.Reason == "PREFLIGHT_VOLUME_BELOW_MIN_OR_INVALID",
            "W4A-P2.1: DryRun rejects volume below MinVolumeUnits after RoundingMode.Down");

        var rTightStop = gw.SubmitEntry(req with { StopPrice = 1.0998m }, baseCtx);
        check(!rTightStop.PreFlightPassed && !rTightStop.OrderTransmitted && rTightStop.Reason == "PREFLIGHT_STOP_TOO_CLOSE",
            "W4A-P2.1: DryRun rejects stop closer than MinStopLossDistance");

        var rDupHist = gw.SubmitEntry(req, baseCtx with { ExistingHistoryLabels = new[] { label } });
        check(!rDupHist.PreFlightPassed && !rDupHist.OrderTransmitted && rDupHist.Reason == "PREFLIGHT_DUPLICATE_LABEL",
            "W4A-P2.1: DryRun rejects duplicate label present in History");

        var rOk = gw.SubmitEntry(req, baseCtx);
        check(rOk.PreFlightPassed && !rOk.OrderTransmitted && rOk.NormalizedVolumeUnits == 2_000m && rOk.Reason == "DRY_RUN_NO_ORDER_SENT",
            $"W4A-P2.1: DryRun normalizes 2750->2000 (RoundingMode.Down) and transmits 0 real orders ({rOk.Reason})");

        var rDupSelf = gw.SubmitEntry(req, baseCtx);
        check(!rDupSelf.PreFlightPassed && !rDupSelf.OrderTransmitted && rDupSelf.Reason == "PREFLIGHT_DUPLICATE_LABEL",
            "W4A-P2.1: DryRun deduplicates repeat submission of same idempotent label");

        var rCloseOk = gw.SubmitClose(new CloudCloseExecutionRequest(entryTs + 4 * barPeriodMs, "POS-42", "EURUSD", 1_000m, "HORIZON_EXIT"), baseCtx);
        check(rCloseOk.PreFlightPassed && !rCloseOk.OrderTransmitted && rCloseOk.Reason == "DRY_RUN_CLOSE_NO_ORDER_SENT:HORIZON_EXIT",
            "W4A-P2.1: DryRun close passes pre-flight with OrderTransmitted=false");

        check(gw.Receipts.All(r => !r.OrderTransmitted), "W4A-P2.1: 100% of DryRunExecutionGateway receipts have OrderTransmitted=false");
    }

    private static void TestCleanSlateReplayCliDeterminism(Action<bool, string> check)
    {
        var s150a = CleanSlateReplayCli.Execute(new[] { "--synthetic-smoke", "--initial-equity", "150", "--mode", "LiveOperational" }, out _);
        var s150b = CleanSlateReplayCli.Execute(new[] { "--synthetic-smoke", "--initial-equity", "150", "--mode", "LiveOperational" }, out _);
        var s1000 = CleanSlateReplayCli.Execute(new[] { "--synthetic-smoke", "--initial-equity", "1000", "--mode", "LiveOperational" }, out _);
        var sHist300 = CleanSlateReplayCli.Execute(new[] { "--synthetic-smoke", "--initial-equity", "300", "--mode", "HistoricalQualification" }, out _);

        check(s150a.DeterministicDigestSha256 == s150b.DeterministicDigestSha256 && s150a.StrictBrokerParity,
            "W4A-P1.2: clean-slate-replay CLI is bit-exact deterministic with strict broker parity default");
        check(s150a.FloorEur == 108.00m && s1000.FloorEur == 720.00m && sHist300.FloorEur == 216.00m,
            $"W4A-P1.2: clean-slate-replay CLI floors scale dynamically (150->{s150a.FloorEur}, 1000->{s1000.FloorEur}, Hist300->{sHist300.FloorEur})");
    }

    private static void TestR2m1MarketHoursGapExemptionVsMidSessionGap(Action<bool, string> check)
    {
        // Monday 2025-10-06 20:58 UTC -> 22:02 UTC with daily maintenance break 21:00..22:00 UTC
        var t0 = new DateTimeOffset(2025, 10, 6, 20, 58, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var tEnd = new DateTimeOffset(2025, 10, 6, 22, 2, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var breakStart = new DateTimeOffset(2025, 10, 6, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var breakEnd = new DateTimeOffset(2025, 10, 6, 22, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        var bars = new List<HistoricalM1Bar>();
        for (var ts = t0; ts <= tEnd; ts += 60_000L)
        {
            if (ts >= breakStart && ts < breakEnd)
                continue; // Scheduled maintenance closure
            bars.Add(new HistoricalM1Bar(ts, High: ts == t0 + 60_000L ? 105m : 101m, Low: 99m, Close: 100m));
        }

        // Schedule: Monday open 00:00-21:00 and 22:00-23:59 (closed 21:00-22:00)
        var schedule = new MarketHoursSchedule(new[]
        {
            new MarketTradingSessionUtc(DayOfWeek.Monday, TimeSpan.Zero, DayOfWeek.Monday, TimeSpan.FromHours(21)),
            new MarketTradingSessionUtc(DayOfWeek.Monday, TimeSpan.FromHours(22), DayOfWeek.Tuesday, TimeSpan.Zero),
        });

        var pos = new HistoricalPositionInterval("P-MH", "XAU_EUR", 1, 10m, t0, tEnd, 100m, 100m);
        var covWithSchedule = new HistoricalSymbolCoverage(
            Symbol: "XAU_EUR", ServerFirstBarOpenTimeUtcMs: t0 - 60_000L, Bars: bars,
            IsQuoteEur: true, MarketHours: schedule);

        var okRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational, InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: new[] { pos },
            SymbolCoverage: new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal) { ["XAU_EUR"] = covWithSchedule },
            AsOfUtcMs: tEnd, CurrentEquityEur: 300m));

        check(okRes.IsValid && !okRes.HasCoverageGap && okRes.CanOpenNewRisk && okRes.MaxObservedFloatingUpperBoundEquityEur == 350m,
            $"W4A-R2m1: MarketHours scheduled maintenance break 21:00-22:00 UTC exempted, exact MFE=350 EUR (valid={okRes.IsValid}, eq={okRes.MaxObservedFloatingUpperBoundEquityEur})");

        // Now remove one in-session bar (20:59 UTC while market IS open) -> MUST fail closed with INTERNAL_BAR_GAP!
        var barsWithRealGap = bars.Where(b => b.OpenTimeUtcMs != t0 + 60_000L).ToList();
        var covRealGap = covWithSchedule with { Bars = barsWithRealGap };
        var gapRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational, InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: new[] { pos },
            SymbolCoverage: new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal) { ["XAU_EUR"] = covRealGap },
            AsOfUtcMs: tEnd, CurrentEquityEur: 300m));

        check(!gapRes.IsValid && gapRes.HasCoverageGap && !gapRes.CanOpenNewRisk &&
              gapRes.CoverageGaps.Any(g => g.StartsWith("INTERNAL_BAR_GAP:XAU_EUR:", StringComparison.Ordinal)),
            $"W4A-R2m1: True mid-session missing M1 bar still fails closed with INTERNAL_BAR_GAP ({gapRes.FailureReason})");

        // Holiday window exemption check
        var holidaySchedule = new MarketHoursSchedule(
            new[] { new MarketTradingSessionUtc(DayOfWeek.Monday, TimeSpan.Zero, DayOfWeek.Tuesday, TimeSpan.Zero) },
            new[] { new MarketClosedIntervalUtc(breakStart, breakEnd) });
        var holRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational, InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: new[] { pos },
            SymbolCoverage: new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
            {
                ["XAU_EUR"] = covWithSchedule with { MarketHours = holidaySchedule },
            },
            AsOfUtcMs: tEnd, CurrentEquityEur: 300m));
        check(holRes.IsValid && !holRes.HasCoverageGap, "W4A-R2m1: Explicit MarketClosedIntervalUtc holiday window exempted cleanly");
    }

    private static void TestR2m2TwoHopUsdFxConversionAndFailClosed(Action<bool, string> check)
    {
        // 1. ContractTermsResolver 2-hop HKD -> USD -> EUR via USDHKD (7.80) and EURUSD (1.10)
        var ok2Hop = CloudContractTermsValidator.TryResolveTwoHopUsdRate(
            "HKD", "EUR",
            sym => sym switch { "USDHKD" => 7.80m, "EURUSD" => 1.10m, _ => (decimal?)null },
            out var hkdToEur);
        var expectedRate = (1m / 7.80m) * (1m / 1.10m);
        check(ok2Hop && Math.Abs(hkdToEur - expectedRate) < 0.0000001m,
            $"W4A-R2m2: 2-hop HKD->USD->EUR resolved accurately ({hkdToEur:F6} vs {expectedRate:F6})");

        var fail2Hop = CloudContractTermsValidator.TryResolveTwoHopUsdRate(
            "HKD", "EUR",
            sym => sym == "USDHKD" ? 7.80m : (decimal?)null,
            out _);
        check(!fail2Hop, "W4A-R2m2: 2-hop resolver fails closed when leg 2 (EURUSD) is missing");

        // 2. CleanSlateSymbolHistoryPlanner plans 2-hop windows and registers both legs
        var existingSyms = new HashSet<string>(StringComparer.Ordinal) { "HK50", "USDHKD", "EURUSD" };
        var planned = CleanSlateSymbolHistoryPlanner.PlanWindows(
            new[] { ("HK50", 1_760_000_000_000L) },
            sym => sym switch { "HK50" => "HKD", "USDHKD" => "HKD", "EURUSD" => "USD", _ => null },
            sym => existingSyms.Contains(sym),
            "EUR");

        check(planned.TryGetValue("HK50", out var hkPlan) &&
              hkPlan.FxToEurSymbol == "USDHKD" && hkPlan.FxInvert &&
              hkPlan.FxLeg2ToEurSymbol == "EURUSD" && hkPlan.FxLeg2Invert &&
              planned.ContainsKey("USDHKD") && planned.ContainsKey("EURUSD"),
            "W4A-R2m2: HistoryPlanner resolves 2-hop USDHKD + EURUSD and registers both legs");

        // 3. HistoricalFloatingPeakReconstructor 2-hop conservative upper bound + fail-closed when leg 2 missing
        var t0 = new DateTimeOffset(2025, 10, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var t1 = t0 + 60_000L;
        var pos = new HistoricalPositionInterval("P-HK", "HK50", 1, 10m, t0, t1, 100m, 100m);

        var hkCov = new HistoricalSymbolCoverage(
            Symbol: "HK50", ServerFirstBarOpenTimeUtcMs: t0 - 60_000L,
            Bars: new[] { new HistoricalM1Bar(t0, 110m, 100m, 100m), new HistoricalM1Bar(t1, 100m, 100m, 100m) },
            FxToEurSymbol: "USDHKD", FxInvert: true, IsQuoteEur: false,
            FxLeg2ToEurSymbol: "EURUSD", FxLeg2Invert: true);

        var leg1Cov = new HistoricalSymbolCoverage(
            Symbol: "USDHKD", ServerFirstBarOpenTimeUtcMs: t0 - 60_000L,
            Bars: new[] { new HistoricalM1Bar(t0, 7.85m, 7.80m, 7.82m), new HistoricalM1Bar(t1, 7.85m, 7.80m, 7.82m) },
            FxToEurSymbol: "USDHKD", FxInvert: true, IsQuoteEur: false,
            FxLeg2ToEurSymbol: "EURUSD", FxLeg2Invert: true);

        var leg2Cov = new HistoricalSymbolCoverage(
            Symbol: "EURUSD", ServerFirstBarOpenTimeUtcMs: t0 - 60_000L,
            Bars: new[] { new HistoricalM1Bar(t0, 1.12m, 1.10m, 1.11m), new HistoricalM1Bar(t1, 1.12m, 1.10m, 1.11m) },
            FxToEurSymbol: "EURUSD", FxInvert: true, IsQuoteEur: false);

        var twoHopRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational, InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: new[] { pos },
            SymbolCoverage: new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
            {
                ["HK50"] = hkCov,
                ["USDHKD"] = leg1Cov,
                ["EURUSD"] = leg2Cov,
            },
            AsOfUtcMs: t1, CurrentEquityEur: 300m));

        // Gross quote = +10 * (110 - 100) = +100 HKD. Conservative fxMax = (1/7.80) * (1/1.10) -> ~11.65501 EUR -> Eq = 311.65501 EUR
        var expectedPeakEq = 300m + (100m * ((1m / 7.80m) * (1m / 1.10m)));
        check(twoHopRes.IsValid && !twoHopRes.HasCoverageGap &&
              Math.Abs(twoHopRes.MaxObservedFloatingUpperBoundEquityEur - expectedPeakEq) < 0.001m,
            $"W4A-R2m2: 2-hop MFE conservative upper bound exact ({twoHopRes.MaxObservedFloatingUpperBoundEquityEur:F4} vs {expectedPeakEq:F4})");

        // Fail-closed when Leg 2 coverage is missing
        var missingLeg2Res = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational, InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: new[] { pos },
            SymbolCoverage: new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
            {
                ["HK50"] = hkCov,
                ["USDHKD"] = leg1Cov,
            },
            AsOfUtcMs: t1, CurrentEquityEur: 300m));

        check(!missingLeg2Res.IsValid && missingLeg2Res.HasCoverageGap && !missingLeg2Res.CanOpenNewRisk &&
              missingLeg2Res.CoverageGaps.Any(g => g.StartsWith("MISSING_FX_LEG2_COVERAGE:EURUSD:", StringComparison.Ordinal)),
            $"W4A-R2m2: Missing Leg 2 FX coverage fails closed ({missingLeg2Res.FailureReason})");
    }

    private static void TestCleanSlateFitnessEvaluatorOwnerAlignment(Action<bool, string> check)
    {
        const long hourMs = 3_600_000L;
        const long weekMs = CleanSlateFitnessEvaluator.IsoWeekMs;
        // Monday 2026-01-05 00:00:00 UTC (canonical ISO week boundary)
        var week1Start = new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var week2Start = week1Start + weekMs;
        var week3Start = week2Start + weekMs;
        var week4Start = week3Start + weekMs;

        static List<CleanSlateFitnessTradePoint> MakeWeekTrades(long weekStartMs, int count, decimal pnlEach, string[] symbols, string idPrefix)
        {
            var list = new List<CleanSlateFitnessTradePoint>(count);
            for (var i = 0; i < count; i++)
            {
                var sym = symbols[i % symbols.Length];
                list.Add(new CleanSlateFitnessTradePoint(
                    CloseTimeUtcMs: weekStartMs + ((i + 1) * hourMs),
                    NetProfitEur: pnlEach,
                    Symbol: sym,
                    PositionId: $"{idPrefix}-{i}",
                    IsCompleteRoundTrip: true,
                    IsLegitimatelyFunded: true,
                    IsPartialReduction: false,
                    IsSignalOnly: false,
                    ExitReason: "HORIZON_EXIT"));
            }
            return list;
        }

        string[] commonPortfolio = ["ETHUSD", "SpotCrude", "US500"];

        // 1. Common portfolio aggregation: 7 ETHUSD + 7 SpotCrude + 7 US500 = 21 complete round trips in eligible week -> PASS
        var portfolio21 = MakeWeekTrades(week1Start, 21, 5m, commonPortfolio, "PORT21");
        var pass21 = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 105m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.06m,
            TotalTrades: 21, WinningTrades: 15, LosingTrades: 6, ProfitFactor: 2.4,
            ClosedTrades: portfolio21,
            EvaluationStartUtcMs: week1Start,
            EvaluationEndUtcMs: week2Start));
        check(pass21.SearchEligible && pass21.Score > 0d && pass21.Hard21AllEligibleWeeksMet &&
              pass21.CompleteRoundTrips == 21 && pass21.EligibleWeeksCount == 1 && pass21.MinEligibleWeekRoundTrips == 21,
            $"HARD21-PASS: 7 ETHUSD + 7 SpotCrude + 7 US500 = 21 complete round trips in eligible week PASSES (Score={pass21.Score:F2})");

        // 2. 20 complete round trips in an eligible week -> HARD FAIL (disqualified, NOT soft penalty!)
        var trades20 = MakeWeekTrades(week1Start, 20, 5m, commonPortfolio, "PORT20");
        var fail20 = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 100m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.06m,
            TotalTrades: 20, WinningTrades: 15, LosingTrades: 5, ProfitFactor: 2.4,
            ClosedTrades: trades20,
            EvaluationStartUtcMs: week1Start,
            EvaluationEndUtcMs: week2Start));
        check(!fail20.SearchEligible && fail20.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              !fail20.Hard21AllEligibleWeeksMet && fail20.MinEligibleWeekRoundTrips == 20 &&
              fail20.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            "HARD21-FAIL-20: 20 complete round trips in an eligible week is strictly disqualified with HARD21_ELIGIBLE_WEEK_BELOW_21");

        // 3. Per-week gate (NOT average): Week 1 = 30 round trips, Week 2 = 20 round trips (avg 25, total 50) -> FAIL
        var avgTrapTrades = new List<CleanSlateFitnessTradePoint>();
        avgTrapTrades.AddRange(MakeWeekTrades(week1Start, 30, 4m, commonPortfolio, "AVG-W1"));
        avgTrapTrades.AddRange(MakeWeekTrades(week2Start, 20, 4m, commonPortfolio, "AVG-W2"));
        var failAvgTrap = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 200m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.06m,
            TotalTrades: 50, WinningTrades: 35, LosingTrades: 15, ProfitFactor: 2.5,
            ClosedTrades: avgTrapTrades,
            EvaluationStartUtcMs: week1Start,
            EvaluationEndUtcMs: week3Start));
        check(!failAvgTrap.SearchEligible && failAvgTrap.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              failAvgTrap.EligibleWeeksCount == 2 && failAvgTrap.EligibleWeeksMeetingHard21 == 1 &&
              failAvgTrap.MinEligibleWeekRoundTrips == 20 &&
              failAvgTrap.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            "HARD21-PER-WEEK: 30 in W1 + 20 in W2 (avg 25) strictly FAILS because W2 < 21");

        // 4. Dead eligible weeks with 0 trades at start & end of EvaluationStartUtcMs..EvaluationEndUtcMs -> FAIL
        var middleOnlyTrades = MakeWeekTrades(week2Start, 25, 5m, commonPortfolio, "MID-W2");
        var failDeadStartEnd = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 125m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 25, WinningTrades: 20, LosingTrades: 5, ProfitFactor: 3.0,
            ClosedTrades: middleOnlyTrades,
            EvaluationStartUtcMs: week1Start,
            EvaluationEndUtcMs: week4Start)); // W1 (0 trades), W2 (25 trades), W3 (0 trades)
        check(!failDeadStartEnd.SearchEligible && failDeadStartEnd.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              failDeadStartEnd.EligibleWeeksCount == 3 && failDeadStartEnd.EligibleWeeksMeetingHard21 == 1 &&
              failDeadStartEnd.MinEligibleWeekRoundTrips == 0 &&
              failDeadStartEnd.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            "HARD21-DEAD-BOUNDARIES: 0-trade eligible weeks at start (W1) and end (W3) of evaluation window strictly FAIL HARD21");

        // 5. Partial reductions & raw signals & unfunded entries do NOT count toward HARD21
        // 5a. 25 partial closes of ONE PositionId -> collapsed to 1 complete round trip -> FAIL
        var partialSamePos = new List<CleanSlateFitnessTradePoint>(25);
        for (var i = 0; i < 25; i++)
            partialSamePos.Add(new CleanSlateFitnessTradePoint(
                week1Start + ((i + 1) * hourMs), 4m, "ETHUSD", PositionId: "SINGLE-POS-1",
                IsCompleteRoundTrip: true, IsLegitimatelyFunded: true, IsPartialReduction: false));
        var failPartialSamePos = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 100m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 25, WinningTrades: 25, LosingTrades: 0, ProfitFactor: double.PositiveInfinity,
            ClosedTrades: partialSamePos,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));
        check(!failPartialSamePos.SearchEligible && failPartialSamePos.CompleteRoundTrips == 1 &&
              failPartialSamePos.ExcludedNonCompleteEntries == 24 &&
              failPartialSamePos.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            "HARD21-PARTIAL-SAME-POS: 25 partial closes on 1 PositionId collapse to 1 complete round trip and FAIL");

        // 5b. 18 complete + 5 partial reductions + 5 raw signals + 5 unfunded entries -> only 18 count -> FAIL
        var mixedNonComplete = MakeWeekTrades(week1Start, 18, 5m, commonPortfolio, "COMP");
        for (var i = 0; i < 5; i++)
        {
            mixedNonComplete.Add(new CleanSlateFitnessTradePoint(
                week1Start + ((20 + i) * hourMs), 2m, "ETHUSD", $"PART-{i}",
                IsCompleteRoundTrip: false, IsLegitimatelyFunded: true, IsPartialReduction: true));
            mixedNonComplete.Add(new CleanSlateFitnessTradePoint(
                week1Start + ((30 + i) * hourMs), 2m, "US500", $"SIG-{i}",
                IsCompleteRoundTrip: true, IsLegitimatelyFunded: true, IsPartialReduction: false, IsSignalOnly: true));
            mixedNonComplete.Add(new CleanSlateFitnessTradePoint(
                week1Start + ((40 + i) * hourMs), 2m, "SpotCrude", $"UNF-{i}",
                IsCompleteRoundTrip: true, IsLegitimatelyFunded: false, IsPartialReduction: false));
        }
        var failMixed = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 120m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 33, WinningTrades: 28, LosingTrades: 5, ProfitFactor: 3.0,
            ClosedTrades: mixedNonComplete,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));
        check(!failMixed.SearchEligible && failMixed.CompleteRoundTrips == 18 &&
              failMixed.ExcludedNonCompleteEntries == 15 &&
              failMixed.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            "HARD21-EXCLUDE-NONCOMPLETE: Partial reductions, signals, and unfunded entries are strictly excluded (18 < 21 -> FAIL)");

        // 5c. Synthetic END_OF_WINDOW and FLOOR_GUARD_PENDING_AT_END exits do NOT count as IsHard21Eligible
        check(!CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("END_OF_WINDOW", requireNonEmpty: true) &&
              !CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("FLOOR_GUARD_PENDING_AT_END", requireNonEmpty: true) &&
              !CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("PARTIAL_REDUCTION", requireNonEmpty: true) &&
              CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("HORIZON_EXIT", requireNonEmpty: true) &&
              CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("STOP_LOSS", requireNonEmpty: true),
            "HARD21-EXIT-REASON: END_OF_WINDOW, FLOOR_GUARD_PENDING_AT_END, and PARTIAL exits are strictly excluded from HARD21");

        var syntheticExitTrades = MakeWeekTrades(week1Start, 19, 5m, commonPortfolio, "REAL");
        syntheticExitTrades.Add(new CleanSlateFitnessTradePoint(week1Start + (30 * hourMs), 5m, "ETHUSD", "EOW-1", ExitReason: "END_OF_WINDOW"));
        syntheticExitTrades.Add(new CleanSlateFitnessTradePoint(week1Start + (31 * hourMs), 5m, "US500", "EOW-2", ExitReason: "END_OF_WINDOW"));
        syntheticExitTrades.Add(new CleanSlateFitnessTradePoint(week1Start + (32 * hourMs), 5m, "SpotCrude", "FGP-1", ExitReason: "FLOOR_GUARD_PENDING_AT_END"));
        var failSyntheticExits = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 110m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 22, WinningTrades: 22, LosingTrades: 0, ProfitFactor: double.PositiveInfinity,
            ClosedTrades: syntheticExitTrades,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));
        check(!failSyntheticExits.SearchEligible && failSyntheticExits.CompleteRoundTrips == 19 &&
              failSyntheticExits.ExcludedNonCompleteEntries == 3 &&
              failSyntheticExits.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            "HARD21-SYNTHETIC-EXITS: END_OF_WINDOW and FLOOR_GUARD_PENDING_AT_END do NOT count toward HARD21 (19 < 21 -> FAIL)");

        // 5d. Broker raw History + OpenPositionIds parity (mirrors MxmCloud.CommonBookFitness.cs)
        var rawHistory = new List<CleanSlateRawBrokerTrade>();
        for (var i = 0; i < 20; i++)
            rawHistory.Add(new CleanSlateRawBrokerTrade(week1Start + ((i + 1) * hourMs), 5d, commonPortfolio[i % 3], PositionId: $"{100 + i}"));
        // 5 partial closes of still-open position "999"
        for (var i = 0; i < 5; i++)
            rawHistory.Add(new CleanSlateRawBrokerTrade(week1Start + ((25 + i) * hourMs), 2d, "ETHUSD", PositionId: "999"));
        var failOpenPartialRaw = CleanSlateFitnessEvaluator.EvaluateFromRawDoubles(
            netProfit: 110d, terminalEquity: 410d, fallbackAccountBalance: 300d,
            maxEquityDrawdownPct: 5d, maxBalanceDrawdownPct: 4d,
            totalTrades: 25d, winningTrades: 25d, losingTrades: 0d, profitFactor: double.PositiveInfinity,
            rawClosedTrades: rawHistory,
            openPositionIds: new[] { "999" },
            evaluationStartUtcMs: week1Start, evaluationEndUtcMs: week2Start);
        check(!failOpenPartialRaw.SearchEligible && failOpenPartialRaw.CompleteRoundTrips == 20 &&
              failOpenPartialRaw.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            "HARD21-BROKER-OPEN-PARTIAL: History rows belonging to still-open PositionId are excluded (20 < 21 -> FAIL)");

        // 6. Prospectively ineligible weeks (market closed / no coverage) with 0 trades do NOT fail HARD21 and preserve right to abstain!
        var abstainWeeks = new[]
        {
            new CleanSlateEligibleWeek(CleanSlateFitnessEvaluator.FormatIsoWeekKey(week1Start), week1Start, week2Start, IsProspectivelyEligible: true),
            new CleanSlateEligibleWeek(CleanSlateFitnessEvaluator.FormatIsoWeekKey(week2Start), week2Start, week3Start, IsProspectivelyEligible: false, IneligibilityReason: "MARKET_CLOSED_NO_COVERAGE"),
            new CleanSlateEligibleWeek(CleanSlateFitnessEvaluator.FormatIsoWeekKey(week3Start), week3Start, week4Start, IsProspectivelyEligible: true),
        };
        var abstainTrades = new List<CleanSlateFitnessTradePoint>();
        abstainTrades.AddRange(MakeWeekTrades(week1Start, 21, 5m, commonPortfolio, "ABS-W1"));
        abstainTrades.AddRange(MakeWeekTrades(week3Start, 22, 5m, commonPortfolio, "ABS-W3"));
        var passAbstain = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 215m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.06m,
            TotalTrades: 43, WinningTrades: 30, LosingTrades: 13, ProfitFactor: 2.3,
            ClosedTrades: abstainTrades,
            SystemWeeks: abstainWeeks));
        check(passAbstain.SearchEligible && passAbstain.Score > 0d && passAbstain.Hard21AllEligibleWeeksMet &&
              passAbstain.EligibleWeeksCount == 2 && passAbstain.IneligibleWeeksCount == 1 &&
              passAbstain.MinEligibleWeekRoundTrips == 21,
            $"HARD21-INELIGIBLE-WEEK-ABSTAIN: 0 trades in prospectively ineligible week does NOT fail HARD21 and preserves right to abstain (Score={passAbstain.Score:F2})");

        // 6b. All weeks ineligible (0 eligible weeks) -> fail-closed NO_PROSPECTIVELY_ELIGIBLE_WEEKS
        var allIneligible = new[]
        {
            new CleanSlateEligibleWeek(CleanSlateFitnessEvaluator.FormatIsoWeekKey(week1Start), week1Start, week2Start, IsProspectivelyEligible: false, IneligibilityReason: "NO_COVERAGE"),
        };
        var failNoEligibleWeeks = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 100m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 21, WinningTrades: 21, LosingTrades: 0, ProfitFactor: double.PositiveInfinity,
            ClosedTrades: portfolio21,
            SystemWeeks: allIneligible));
        check(!failNoEligibleWeeks.SearchEligible && failNoEligibleWeeks.Rejections.Contains("NO_PROSPECTIVELY_ELIGIBLE_WEEKS"),
            "HARD21-ZERO-ELIGIBLE-WEEKS: Zero prospectively eligible weeks fails closed with NO_PROSPECTIVELY_ELIGIBLE_WEEKS");

        // 7. Disqualifies DD >= 30% (strict inequality < 30%)
        var ddBreach = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 120m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.30m, MaxBalanceDrawdownFraction: 0.15m,
            TotalTrades: 21, WinningTrades: 15, LosingTrades: 6, ProfitFactor: 2.2,
            ClosedTrades: portfolio21,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));
        check(!ddBreach.SearchEligible && ddBreach.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              ddBreach.Rejections.Contains("DRAWDOWN_CEILING_BREACHED_GE_30PCT"),
            "W4A-P3: GetFitness hard-disqualifies DD >= 30%");

        // 8. Disqualifies non-positive net profit
        var negProfit = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: -5m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 21, WinningTrades: 10, LosingTrades: 11, ProfitFactor: 0.95,
            ClosedTrades: portfolio21,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));
        check(!negProfit.SearchEligible && negProfit.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              negProfit.Rejections.Contains("NON_POSITIVE_NET_PROFIT"),
            "W4A-P3: GetFitness hard-disqualifies non-positive NET profit");

        // 9. Steady multi-week HARD21 strategy strictly outperforms lucky single-trade spike with same NetProfit & DD
        var steadyTrades = new List<CleanSlateFitnessTradePoint>();
        steadyTrades.AddRange(MakeWeekTrades(week1Start, 21, 3m, commonPortfolio, "ST-W1"));
        steadyTrades.AddRange(MakeWeekTrades(week2Start, 21, 3m, commonPortfolio, "ST-W2"));

        var spikeTrades = new List<CleanSlateFitnessTradePoint>();
        spikeTrades.Add(new CleanSlateFitnessTradePoint(week1Start + hourMs, 115m, "ETHUSD", "SPK-BIG"));
        spikeTrades.AddRange(MakeWeekTrades(week1Start + (2 * hourMs), 20, 0.25m, commonPortfolio, "SPK-W1"));
        spikeTrades.AddRange(MakeWeekTrades(week2Start, 21, 0.2857m, commonPortfolio, "SPK-W2"));

        var steadyReceipt = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 126m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.06m,
            TotalTrades: 42, WinningTrades: 42, LosingTrades: 0, ProfitFactor: 4.0,
            ClosedTrades: steadyTrades,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week3Start));

        var spikeReceipt = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 126m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.06m,
            TotalTrades: 42, WinningTrades: 42, LosingTrades: 0, ProfitFactor: 4.0,
            ClosedTrades: spikeTrades,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week3Start));

        check(steadyReceipt.SearchEligible && spikeReceipt.SearchEligible && steadyReceipt.Score > spikeReceipt.Score * 2.0d,
            $"W4A-P3: Steady HARD21 strategy ({steadyReceipt.Score:F2}) strictly outperforms single-trade spike ({spikeReceipt.Score:F2})");

        // 10. Dynamic capital scale invariance across 150, 300, 1000 EUR (identical 40% net return & 8% DD -> identical score)
        var trades150 = MakeWeekTrades(week1Start, 21, 60m / 21m, commonPortfolio, "C150");
        var trades1000 = MakeWeekTrades(week1Start, 21, 400m / 21m, commonPortfolio, "C1000");
        var r150 = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 60m, InitialEquityEur: 150m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.08m,
            TotalTrades: 21, WinningTrades: 15, LosingTrades: 6, ProfitFactor: 2.0,
            ClosedTrades: trades150,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));
        var r1000 = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 400m, InitialEquityEur: 1_000m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.08m,
            TotalTrades: 21, WinningTrades: 15, LosingTrades: 6, ProfitFactor: 2.0,
            ClosedTrades: trades1000,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));

        check(r150.SearchEligible && r1000.SearchEligible && Math.Abs(r150.Score - r1000.Score) < 1e-9d,
            $"W4A-P3: Fitness evaluator is strictly scale-invariant across 150 EUR and 1000 EUR ({r150.Score:F6} == {r1000.Score:F6})");

        // === R2 Regression Witnesses (R1-M1/W15, R1-M2/W5, R1-M3/W16, R1-m1/W11, R1-m2/W6) ===

        // 11. R1-M1 (W15): 52-week Cloud backtest with 21 round trips in Week 20 and 51 dead weeks -> HARD FAIL
        var yStart = new DateTimeOffset(2025, 1, 6, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(); // Mon 2025-01-06
        var yEnd = new DateTimeOffset(2026, 1, 2, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() + 1L; // Fri week 52
        var w20Start = yStart + (19L * weekMs);
        var w15Raw = new List<CleanSlateRawBrokerTrade>(21);
        for (var i = 0; i < 21; i++)
            w15Raw.Add(new CleanSlateRawBrokerTrade(w20Start + ((i + 1) * hourMs), 5d, commonPortfolio[i % 3], PositionId: $"W15-{i}"));
        var w15Res = CleanSlateFitnessEvaluator.EvaluateFromRawDoubles(
            netProfit: 105d, terminalEquity: 405d, fallbackAccountBalance: 300d,
            maxEquityDrawdownPct: 5d, maxBalanceDrawdownPct: 4d,
            totalTrades: 21d, winningTrades: 18d, losingTrades: 3d, profitFactor: 3.5d,
            rawClosedTrades: w15Raw,
            evaluationStartUtcMs: yStart,
            evaluationEndUtcMs: yEnd);
        check(!w15Res.SearchEligible && w15Res.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              w15Res.EligibleWeeksCount == 52 && w15Res.EligibleWeeksMeetingHard21 == 1 &&
              w15Res.MinEligibleWeekRoundTrips == 0 && w15Res.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            $"HARD21-R1-M1 (W15): 52-week backtest with 51 dead weeks strictly FAILS (EligWeeks={w15Res.EligibleWeeksCount}, Min={w15Res.MinEligibleWeekRoundTrips})");

        // 12. R1-M2 (W5): PositionId with earlier partial leg + terminal END_OF_WINDOW leg -> ENTIRE position excluded!
        var w5Trades = MakeWeekTrades(week1Start, 20, 5m, commonPortfolio, "W5-LEGIT");
        w5Trades.Add(new CleanSlateFitnessTradePoint(week1Start + (25 * hourMs), 3m, "ETHUSD", "SYNTH_POS",
            IsCompleteRoundTrip: true, IsLegitimatelyFunded: true, IsPartialReduction: false, ExitReason: ""));
        w5Trades.Add(new CleanSlateFitnessTradePoint(week1Start + (30 * hourMs), 2m, "ETHUSD", "SYNTH_POS",
            IsCompleteRoundTrip: false, IsLegitimatelyFunded: true, IsPartialReduction: false, ExitReason: "END_OF_WINDOW"));
        var w5Res = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 105m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 22, WinningTrades: 22, LosingTrades: 0, ProfitFactor: double.PositiveInfinity,
            ClosedTrades: w5Trades,
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));
        check(!w5Res.SearchEligible && w5Res.CompleteRoundTrips == 20 && w5Res.ExcludedNonCompleteEntries == 2 &&
              w5Res.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            $"HARD21-R1-M2 (W5): Position with partial leg + END_OF_WINDOW terminal leg is fully excluded (Complete={w5Res.CompleteRoundTrips})");

        // 13. R1-M3 (W16): Mon-Fri FX trading weeks are never truncated!
        // 13a. 1 complete FX week (2025-01-06 00:00 .. 2025-01-10 23:00 UTC) with 21 trades -> PASS (both window & bar timestamps)
        var fxW1Start = new DateTimeOffset(2025, 1, 6, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var fxW1End = new DateTimeOffset(2025, 1, 10, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() + 1L;
        var fx1WeekTrades = MakeWeekTrades(fxW1Start, 21, 5m, commonPortfolio, "FX1W");
        var fx1WeekBars = new List<long>();
        for (var d = 0; d < 5; d++)
            for (var h = 0; h < 24; h++)
                fx1WeekBars.Add(fxW1Start + (d * 24L * hourMs) + (h * hourMs));
        var fx1WeekViaBounds = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 105m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 21, WinningTrades: 16, LosingTrades: 5, ProfitFactor: 2.5,
            ClosedTrades: fx1WeekTrades,
            EvaluationStartUtcMs: fxW1Start, EvaluationEndUtcMs: fxW1End));
        var fx1WeekViaBars = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 105m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 21, WinningTrades: 16, LosingTrades: 5, ProfitFactor: 2.5,
            ClosedTrades: fx1WeekTrades,
            SystemWeeks: CleanSlateFitnessEvaluator.BuildSystemWeeksFromBarTimestamps(fx1WeekBars)));
        check(fx1WeekViaBounds.SearchEligible && fx1WeekViaBounds.EligibleWeeksCount == 1 &&
              fx1WeekViaBars.SearchEligible && fx1WeekViaBars.EligibleWeeksCount == 1,
            "HARD21-R1-M3 (W16a): 1 complete Mon-Fri FX week with 21 round trips is eligible and PASSES");

        // 13b. 4 FX weeks (2025-01-06 .. 2025-01-31 23:00 UTC) with 21 trades in W1-W3 and 0 trades in W4 -> HARD FAIL
        var fxW4End = new DateTimeOffset(2025, 1, 31, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() + 1L;
        var fx4WeekTrades = new List<CleanSlateFitnessTradePoint>();
        var fx4WeekBars = new List<long>();
        for (var w = 0; w < 4; w++)
        {
            var ws = fxW1Start + (w * weekMs);
            if (w < 3) fx4WeekTrades.AddRange(MakeWeekTrades(ws, 21, 5m, commonPortfolio, $"FX4W-{w}"));
            for (var d = 0; d < 5; d++)
                for (var h = 0; h < 24; h++)
                    fx4WeekBars.Add(ws + (d * 24L * hourMs) + (h * hourMs));
        }
        var fx4WeekViaBounds = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 315m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 63, WinningTrades: 48, LosingTrades: 15, ProfitFactor: 2.5,
            ClosedTrades: fx4WeekTrades,
            EvaluationStartUtcMs: fxW1Start, EvaluationEndUtcMs: fxW4End));
        var fx4WeekViaBars = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 315m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 63, WinningTrades: 48, LosingTrades: 15, ProfitFactor: 2.5,
            ClosedTrades: fx4WeekTrades,
            SystemWeeks: CleanSlateFitnessEvaluator.BuildSystemWeeksFromBarTimestamps(fx4WeekBars)));
        check(!fx4WeekViaBounds.SearchEligible && fx4WeekViaBounds.EligibleWeeksCount == 4 &&
              fx4WeekViaBounds.MinEligibleWeekRoundTrips == 0 && fx4WeekViaBounds.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21") &&
              !fx4WeekViaBars.SearchEligible && fx4WeekViaBars.EligibleWeeksCount == 4 &&
              fx4WeekViaBars.MinEligibleWeekRoundTrips == 0 && fx4WeekViaBars.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            "HARD21-R1-M3 (W16b): 4 FX weeks with final dead week W4 strictly FAIL (EligWeeks=4, Min=0)");

        // 14. R1-m1 (W11): Epoch timestamps 1970-01-01..1970-01-04 do NOT throw ArgumentOutOfRangeException
        var w11Trades = new List<CleanSlateFitnessTradePoint>(21);
        for (var i = 0; i < 21; i++)
            w11Trades.Add(new CleanSlateFitnessTradePoint(1_000L + (i * 60_000L), 5m, "EURUSD", $"EP-{i}"));
        var w11Res = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 105m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 21, WinningTrades: 21, LosingTrades: 0, ProfitFactor: double.PositiveInfinity,
            ClosedTrades: w11Trades));
        check(w11Res.SearchEligible && w11Res.EligibleWeekRoundTrips.ContainsKey("1969-12-29") &&
              w11Res.EligibleWeekRoundTrips["1969-12-29"] == 21,
            "HARD21-R1-m1 (W11): Epoch 1970-01-01 timestamps map safely to ISO week 1969-12-29 with zero ArgumentOutOfRangeException");

        // 15. R1-m2 (W6): Whitespace-padded OpenPositionIds are trimmed and match PositionId.Trim()
        var w6Trades = MakeWeekTrades(week1Start, 20, 5m, commonPortfolio, "W6-CLOSED");
        w6Trades.Add(new CleanSlateFitnessTradePoint(week1Start + (30 * hourMs), 5m, "ETHUSD", "999"));
        w6Trades.Add(new CleanSlateFitnessTradePoint(week1Start + (31 * hourMs), 5m, "US500", "1000"));
        var w6Res = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 110m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 22, WinningTrades: 22, LosingTrades: 0, ProfitFactor: double.PositiveInfinity,
            ClosedTrades: w6Trades,
            OpenPositionIds: new[] { " 999 ", "\t1000\n", "   " },
            EvaluationStartUtcMs: week1Start, EvaluationEndUtcMs: week2Start));
        check(!w6Res.SearchEligible && w6Res.CompleteRoundTrips == 20 &&
              w6Res.Rejections.Contains("HARD21_ELIGIBLE_WEEK_BELOW_21"),
            $"HARD21-R1-m2 (W6): Whitespace-padded OpenPositionIds are trimmed and excluded identically (Complete={w6Res.CompleteRoundTrips})");
    }
}
