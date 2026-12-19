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

        // R1-M2: 100% win-rate (LosingTrades == 0, WinningTrades == 10, ProfitFactor == +Infinity) MUST be SearchEligible!
        var allWin = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 100m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.02m, MaxBalanceDrawdownFraction: 0.01m,
            TotalTrades: 10, WinningTrades: 10, LosingTrades: 0, ProfitFactor: double.PositiveInfinity));
        check(allWin.SearchEligible && allWin.Score > 0d && double.IsFinite(allWin.Score),
            $"W4A-R1-M2: 100% win-rate with PF=+Infinity is SearchEligible with finite positive score ({allWin.Score:F2})");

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
            OpenPositionIds: new[] { "POS-42" });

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
        const long dayMs = 24L * 60L * 60L * 1000L;
        const long baseTs = 1_760_000_000_000L;

        // 1. Disqualifies DD >= 30%
        var ddBreach = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 120m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.30m, MaxBalanceDrawdownFraction: 0.15m,
            TotalTrades: 20, WinningTrades: 14, LosingTrades: 6, ProfitFactor: 2.2));
        check(!ddBreach.SearchEligible && ddBreach.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              ddBreach.Rejections.Contains("DRAWDOWN_CEILING_BREACHED_GE_30PCT"),
            "W4A-P3: GetFitness hard-disqualifies DD >= 30%");

        // 2. Disqualifies non-positive net profit
        var negProfit = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: -5m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.05m,
            TotalTrades: 20, WinningTrades: 10, LosingTrades: 10, ProfitFactor: 0.95));
        check(!negProfit.SearchEligible && negProfit.Score == CleanSlateFitnessEvaluator.DisqualifiedScore &&
              negProfit.Rejections.Contains("NON_POSITIVE_NET_PROFIT"),
            "W4A-P3: GetFitness hard-disqualifies non-positive NET profit");

        // 3. Consistent HARD21-cadence multi-window strategy strictly beats lucky single-trade spike with same NetProfit & DD
        var steadyTrades = new List<CleanSlateFitnessTradePoint>();
        for (var i = 0; i < 12; i++)
            steadyTrades.Add(new CleanSlateFitnessTradePoint(baseTs + (i * 7L * dayMs), 10m));

        var spikeTrades = new List<CleanSlateFitnessTradePoint>
        {
            new(baseTs, 115m), // Single lucky spike = 95.8% of profit!
            new(baseTs + (50L * dayMs), 2.5m), // 50-day dead gap > HARD21 (21 days)!
            new(baseTs + (77L * dayMs), 2.5m),
        };

        var steadyReceipt = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 120m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.06m,
            TotalTrades: 12, WinningTrades: 12, LosingTrades: 0, ProfitFactor: 4.0,
            ClosedTrades: steadyTrades));

        var spikeReceipt = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 120m, InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.06m,
            TotalTrades: 12, WinningTrades: 12, LosingTrades: 0, ProfitFactor: 4.0,
            ClosedTrades: spikeTrades));

        check(steadyReceipt.SearchEligible && spikeReceipt.SearchEligible && steadyReceipt.Score > spikeReceipt.Score * 2.0d,
            $"W4A-P3: Consistent HARD21 strategy ({steadyReceipt.Score:F2}) strictly outperforms lucky spike/dead-gap ({spikeReceipt.Score:F2})");

        // 4. Scale invariance across 150, 300, 1000 EUR (identical 40% net return & 8% DD -> identical score)
        var r150 = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 60m, InitialEquityEur: 150m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.08m,
            TotalTrades: 20, WinningTrades: 14, LosingTrades: 6, ProfitFactor: 2.0));
        var r1000 = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: 400m, InitialEquityEur: 1_000m,
            MaxEquityDrawdownFraction: 0.08m, MaxBalanceDrawdownFraction: 0.08m,
            TotalTrades: 20, WinningTrades: 14, LosingTrades: 6, ProfitFactor: 2.0));

        check(r150.SearchEligible && r1000.SearchEligible && Math.Abs(r150.Score - r1000.Score) < 1e-9d,
            $"W4A-P3: Fitness evaluator is strictly scale-invariant across 150 EUR and 1000 EUR ({r150.Score:F6} == {r1000.Score:F6})");
    }
}
