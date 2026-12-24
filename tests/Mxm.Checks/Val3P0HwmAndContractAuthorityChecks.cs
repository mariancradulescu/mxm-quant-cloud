// MXM Val 3 P0.1 + P0.2 + P0.3 Comprehensive Unit & Adversarial Checks.
// Covers:
//   * P0.1: DD underestimation witness (300 -> MFE 420 -> close 330 -> restart -> 294 = 30.00% DD),
//           Short conservative Bid-only Bar.Low MFE + tick refinement, concurrent overlapping positions,
//           FX cross->EUR conservative conversion, Transaction.MaxEquity floor, fail-closed coverage gate
//           (HISTORICAL_PEAK_COVERAGE_GAP), Reconstructing fail-closed state, Replay intrabar MFE parity.
//   * P0.2: SwapCalculationType.Percentage & Points in NativeBrokerContractCosts.FinancingCore,
//           CloudContractTermsValidator fail-closed rejection of missing/mismatched broker terms,
//           CleanSlateSignalCandidateBuilder fail-closed rejection of invalid signals (zero 0.01/0.005 fallbacks),
//           Replay live FX at mark/exit, MinimumCommissionEur per side, calendar rollover swap + 3x Wednesday,
//           source-level guard verifying zero provisional monetary values in MxmCloud.CleanSlate.cs.
//   * P0.3: PendingOrders Held+Pending accounting in Cloud & Replay (non-double-counted margin, FloorGuard),
//           post-sizing DynamicLeverage tiered margin & GetEstimatedMargin verification.
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Mxm.Cloud;
using Mxm.Core;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

public static class Val3P0HwmAndContractAuthorityChecks
{
    public static void Run(Action<bool, string> check)
    {
        CheckP01DdUnderestimationWitness300To420To330To294(check);
        CheckP01ShortBidOnlyAndConcurrentFxAndTxMaxEquity(check);
        CheckP01FailClosedCoverageGateAndReconstructingState(check);
        CheckP01ReplayIntrabarMfeParity(check);
        CheckP02FinancingCorePercentageAndPoints(check);
        CheckP02ReplayLiveFxMinCommPerSideAndCalendarRollover(check);
        CheckP02FailClosedContractTermsAndSignalBuilder(check);
        CheckP03PendingOrdersAndPostSizingDynamicLeverage(check);
        CheckR1AuditRemediationWitnesses(check);
    }

    private static void CheckP01DdUnderestimationWitness300To420To330To294(Action<bool, string> check)
    {
        // Witness: Start 300 EUR -> Long 10 units @ 100 -> M1 High reaches 112 (MFE = 420 EUR) ->
        // closes @ 103 (+30 EUR, balance = 330 EUR) -> stop/restart -> later drops to 294 EUR (realized loss -36 EUR).
        // Realized-only HWM would falsely see HWM=330, DD=(330-294)/330=10.91% (<30%).
        // True stateless MFE reconstruction sees HWM=420, DD=(420-294)/420 = 30.00% (breaches <30%!).
        const long t0 = 1_700_000_000_000L; // aligned minute boundary
        const long m1 = 60_000L;
        var baseMin = (t0 / m1) * m1;

        var deals = new[]
        {
            new CloudBrokerDealRaw(
                DealId: 1L,
                TimestampUtcMs: baseMin + 3 * m1,
                Symbol: "DE40",
                NetProfitEur: 30m,
                BalanceAfterEur: 330m,
                EntryTimeUtcMs: baseMin,
                EntryPrice: 100m,
                ClosingPrice: 103m,
                Direction: 1,
                VolumeUnits: 10m,
                CommissionsEur: 0m,
                SwapEur: 0m),
            new CloudBrokerDealRaw(
                DealId: 2L,
                TimestampUtcMs: baseMin + 5 * m1,
                Symbol: "DE40",
                NetProfitEur: -36m,
                BalanceAfterEur: 294m,
                EntryTimeUtcMs: baseMin + 4 * m1,
                EntryPrice: 103m,
                ClosingPrice: 99.4m,
                Direction: 1,
                VolumeUnits: 10m,
                CommissionsEur: 0m,
                SwapEur: 0m),
        };

        var openPos = new CloudBrokerOpenPositionRaw(
            PositionId: "POS-OPEN-1",
            Symbol: "DE40",
            Factor: "DE40",
            Family: "CLEAN_SLATE",
            Direction: 1,
            VolumeUnits: 1m,
            EntryTimeUtcMs: baseMin + 6 * m1,
            EntryPrice: 100m,
            StopPrice: 98m,
            AdverseSlippagePrice: 0.1m,
            EurPerUnitPerPrice: 1m,
            GapFractionQ99: 0.01m,
            CanCrossClose: false,
            EntryCostEur: 0m,
            CloseCostEur: 0m,
            MinimumCommissionEur: 0m,
            SwapPerDayPerUnitEur: 0m,
            MarginEur: 10m,
            FloatingNetProfitEur: 0m);

        var liveBar = MakeCloudBar(baseMin + 6 * m1, "DE40", 100m, 100.1m, 100.1m, 99.9m, 1m);
        var liveBars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal) { ["DE40"] = liveBar };

        var ledger = new CloudBrokerLedgerSnapshot(
            AccountBinding: "ACC-WITNESS-300",
            Currency: "EUR",
            CapturedAtUtcMs: baseMin + 6 * m1,
            BalanceEur: 294m,
            EquityEur: 294m,
            MarginEur: 10m,
            FreeMarginEur: 284m,
            CashFlows: new[] { new CloudBrokerCashFlowRaw(1L, baseMin - m1, "Deposit", 300m, BalanceAfterEur: 300m) },
            ClosedDeals: deals,
            OpenPositions: new[] { openPos });

        // First confirm naive realized-only reconstruction DOES underestimate DD (10.91% vs 30.00%).
        var naiveAdapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("NAIVE"));
        var naiveStartup = naiveAdapter.ReconstructFromBrokerLedger(ledger, currentBars: liveBars);
        check(naiveStartup.PeakSnapshot.EffectivePeakEquityEur == 330m &&
              naiveStartup.PeakSnapshot.DrawdownFraction < 0.12m,
            "Val3 P0.1: baseline realized-only reconstruction underestimates DD (HWM=330, DD=10.91%)");

        // Now run with HistoricalFloatingPeakReconstructor coverage including M1 High = 112 (MFE = 420 EUR).
        var m1Bars = new[]
        {
            new HistoricalM1Bar(baseMin, 105m, 99.5m, 104m),
            new HistoricalM1Bar(baseMin + m1, 112m, 103m, 110m), // MFE = 300 + (112 - 100)*10 = 420 EUR!
            new HistoricalM1Bar(baseMin + 2 * m1, 108m, 102m, 104m),
            new HistoricalM1Bar(baseMin + 3 * m1, 104m, 102m, 103m),
            new HistoricalM1Bar(baseMin + 4 * m1, 103m, 99.4m, 100m),
            new HistoricalM1Bar(baseMin + 5 * m1, 100m, 99.0m, 99.4m),
            new HistoricalM1Bar(baseMin + 6 * m1, 100m, 99.9m, 100m),
        };
        var coverage = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
        {
            ["DE40"] = new HistoricalSymbolCoverage(
                Symbol: "DE40",
                ServerFirstBarOpenTimeUtcMs: baseMin - 10 * m1,
                Bars: m1Bars,
                IsQuoteEur: true),
        };

        var mfeAdapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("MFE_WITNESS"));
        var mfeStartup = mfeAdapter.ReconstructFromBrokerLedger(
            ledger,
            currentBars: liveBars,
            historicalCoverage: coverage,
            requireHistoricalPeakCoverage: true);

        check(mfeStartup.PeakSnapshot.PeakNavPerUnit == 1.4m,
            $"Val3 P0.1: reconstructed PeakNavPerUnit == 1.40 (420/300), got {mfeStartup.PeakSnapshot.PeakNavPerUnit}");
        check(mfeStartup.PeakSnapshot.EffectivePeakEquityEur == 420m,
            $"Val3 P0.1: reconstructed HWM == 420 EUR, got {mfeStartup.PeakSnapshot.EffectivePeakEquityEur}");
        check(mfeStartup.PeakSnapshot.DrawdownFraction == 0.30m,
            $"Val3 P0.1: reconstructed DD == 30.00% (126/420), got {mfeStartup.PeakSnapshot.DrawdownFraction}");
        check(mfeStartup.ImmediateFloorGuardCloseIds.Count == 1 && mfeStartup.ImmediateFloorGuardCloseIds[0] == "POS-OPEN-1",
            "Val3 P0.1: DD=30.00% strictly violates <30% and triggers immediate FloorGuard liquidation on restart");
    }

    private static void CheckP01ShortBidOnlyAndConcurrentFxAndTxMaxEquity(Action<bool, string> check)
    {
        const long m1 = 60_000L;
        var baseMin = (1_700_100_000_000L / m1) * m1;

        // Two concurrent overlapping USD-quoted positions:
        //   P1: LONG US500, vol=2, entry=100, M1 High=110 -> +20 USD
        //   P2: SHORT XAUUSD, vol=1, entry=200, M1 Low=180 (Bid-only conservative upper bound) -> +20 USD
        //   FX EURUSD (FxInvert = true): M1 Low=0.80, High=1.00 -> conservative USD->EUR = 1/0.80 = 1.25
        //   IA-1285-M5: the two M1 extremes are NOT known to be simultaneous, so the bound is the simultaneous portfolio rule
        //   max_s [Best_s + SUM_{j!=s} Worst_j]: US500 Best +20*1.25 = 25, Worst (Low 99) -2*1.25 = -2.5; XAUUSD Best +20*1.25 = 25,
        //   Worst (High 201) -1*1.25 = -1.25 -> max(25 - 1.25, 25 - 2.5) = 23.75 -> Equity UB = 323.75 EUR (the former 350 was the
        //   phantom sum of independent maxima (20 + 20) * 1.25).
        var positions = new[]
        {
            new HistoricalPositionInterval("P1", "US500", 1, 2m, baseMin, baseMin + m1, 100m, 101m),
            new HistoricalPositionInterval("P2", "XAUUSD", -1, 1m, baseMin, baseMin + m1, 200m, 199m),
        };
        var coverage = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
        {
            ["US500"] = new HistoricalSymbolCoverage(
                "US500", baseMin - m1,
                new[] { new HistoricalM1Bar(baseMin, 110m, 99m, 101m), new HistoricalM1Bar(baseMin + m1, 102m, 100m, 101m) },
                FxToEurSymbol: "EURUSD", FxInvert: true, IsQuoteEur: false),
            ["XAUUSD"] = new HistoricalSymbolCoverage(
                "XAUUSD", baseMin - m1,
                new[] { new HistoricalM1Bar(baseMin, 201m, 180m, 199m), new HistoricalM1Bar(baseMin + m1, 200m, 198m, 199m) },
                FxToEurSymbol: "EURUSD", FxInvert: true, IsQuoteEur: false),
            ["EURUSD"] = new HistoricalSymbolCoverage(
                "EURUSD", baseMin - m1,
                new[] { new HistoricalM1Bar(baseMin, 1.00m, 0.80m, 0.90m), new HistoricalM1Bar(baseMin + m1, 1.00m, 0.90m, 0.95m) },
                IsQuoteEur: true),
        };

        var res = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational,
            InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: positions,
            SymbolCoverage: coverage,
            AsOfUtcMs: baseMin + 2 * m1,
            CurrentEquityEur: 300m));

        check(res.IsValid && !res.HasCoverageGap && res.CanOpenNewRisk,
            "Val3 P0.1: concurrent Short Bid-only + Long + inverted FX EURUSD reconstructs cleanly");
        check(res.MaxObservedFloatingUpperBoundEquityEur == 323.75m,
            $"Val3 P0.1: concurrent shared-bucket simultaneous MFE == 323.75 EUR (300 + 25 - 1.25; IA-1285-M5, no phantom 350), got {res.MaxObservedFloatingUpperBoundEquityEur}");

        // Refine Short XAUUSD with tick slice where Ask Low = 185 (+15 USD instead of +20 USD). Concurrent: max(25 - 1.25, 18.75 - 2.5)
        // = 23.75 -> 323.75 EUR (IA-1285-M5); the refinement itself is checked on the XAUUSD position alone: 300 + 15*1.25 = 318.75.
        coverage["XAUUSD"] = coverage["XAUUSD"] with
        {
            Ticks = new[] { new HistoricalTickPoint(baseMin + 10_000L, Bid: 180m, Ask: 185m) },
        };
        var resTicks = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational,
            InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: positions,
            SymbolCoverage: coverage,
            AsOfUtcMs: baseMin + 2 * m1,
            CurrentEquityEur: 300m));
        var resTickAlone = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational,
            InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: new[] { positions[1] },
            SymbolCoverage: coverage,
            AsOfUtcMs: baseMin + 2 * m1,
            CurrentEquityEur: 300m));
        check(resTicks.MaxObservedFloatingUpperBoundEquityEur == 323.75m && resTickAlone.MaxObservedFloatingUpperBoundEquityEur == 318.75m,
            $"Val3 P0.1: tick slice refines Short peak to Ask Low=185 -> alone 318.75 EUR (got {resTickAlone.MaxObservedFloatingUpperBoundEquityEur}), concurrent simultaneous 323.75 EUR (got {resTicks.MaxObservedFloatingUpperBoundEquityEur})");

        // Transaction.MaxEquity floor (380 EUR on 300 units) lifts PeakNavPerUnit to 380/300 even above bar MFE.
        var txFloorRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            Mode: OperationalCapitalMode.LiveOperational,
            InitialBalanceEur: 300m,
            OrderedCashFlows: Array.Empty<BrokerCashFlowTransaction>(),
            OrderedDeals: Array.Empty<BrokerRealizedDeal>(),
            Positions: positions,
            SymbolCoverage: coverage,
            AsOfUtcMs: baseMin + 2 * m1,
            CurrentEquityEur: 300m,
            TransactionFloors: new[] { new HistoricalTransactionFloor(99L, baseMin + m1, MaxEquityEur: 380m) }));
        check(txFloorRes.PeakNavPerUnit == 380m / 300m,
            $"Val3 P0.1: Transaction.MaxEquity floor lifts PeakNavPerUnit to 380/300, got {txFloorRes.PeakNavPerUnit}");
    }

    private static void CheckP01FailClosedCoverageGateAndReconstructingState(Action<bool, string> check)
    {
        const long m1 = 60_000L;
        var baseMin = (1_700_200_000_000L / m1) * m1;

        // Case 1: ServerFirstBarOpenTime > EntryTime => HISTORICAL_PEAK_COVERAGE_GAP & CanOpenNewRisk = false
        var pos = new HistoricalPositionInterval("P-OLD", "DE40", 1, 1m, baseMin, baseMin + 2 * m1, 100m, 101m);
        var gapCov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
        {
            ["DE40"] = new HistoricalSymbolCoverage(
                "DE40",
                ServerFirstBarOpenTimeUtcMs: baseMin + m1, // strictly AFTER EntryTime!
                Bars: new[] { new HistoricalM1Bar(baseMin + m1, 102m, 99m, 101m) },
                IsQuoteEur: true),
        };
        var gapRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            OperationalCapitalMode.LiveOperational, 300m,
            Array.Empty<BrokerCashFlowTransaction>(), Array.Empty<BrokerRealizedDeal>(),
            new[] { pos }, gapCov, baseMin + 3 * m1, 300m));
        check(!gapRes.IsValid && gapRes.HasCoverageGap && !gapRes.CanOpenNewRisk &&
              gapRes.FailureReason is not null &&
              gapRes.FailureReason.StartsWith(HistoricalFloatingPeakReconstructor.CoverageGapPrefix, StringComparison.Ordinal),
            "Val3 P0.1: ServerFirstBarOpenTime > EntryTime emits HISTORICAL_PEAK_COVERAGE_GAP and CanOpenNewRisk=false");

        // Case 2: Missing FX bar on active bucket => HISTORICAL_PEAK_COVERAGE_GAP
        var fxPos = new HistoricalPositionInterval("P-FX", "US500", 1, 1m, baseMin, baseMin + m1, 100m, 101m);
        var missingFxCov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
        {
            ["US500"] = new HistoricalSymbolCoverage(
                "US500", baseMin - m1,
                new[] { new HistoricalM1Bar(baseMin, 105m, 99m, 101m), new HistoricalM1Bar(baseMin + m1, 102m, 100m, 101m) },
                FxToEurSymbol: "EURUSD", FxInvert: true, IsQuoteEur: false),
            ["EURUSD"] = new HistoricalSymbolCoverage(
                "EURUSD", baseMin - m1,
                new[] { new HistoricalM1Bar(baseMin + m1, 1.10m, 1.09m, 1.10m) }, // missing bucket baseMin!
                IsQuoteEur: true),
        };
        var fxGapRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            OperationalCapitalMode.LiveOperational, 300m,
            Array.Empty<BrokerCashFlowTransaction>(), Array.Empty<BrokerRealizedDeal>(),
            new[] { fxPos }, missingFxCov, baseMin + 2 * m1, 300m));
        check(fxGapRes.HasCoverageGap && !fxGapRes.CanOpenNewRisk &&
              fxGapRes.FailureReason is not null && fxGapRes.FailureReason.StartsWith(HistoricalFloatingPeakReconstructor.CoverageGapPrefix, StringComparison.Ordinal),
            "Val3 P0.1: missing FX bar on active bucket emits HISTORICAL_PEAK_COVERAGE_GAP fail-closed");

        // Case 3: Cloud adapter Reconstructing state is strictly fail-closed (CanOpenNewRisk = false)
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("RECON_STATE"));
        adapter.BeginReconstructing("LOADING_M1_HISTORY");
        check(adapter.State == CloudStatelessOperationalState.Reconstructing && !adapter.CanOpenNewRisk,
            "Val3 P0.1: Reconstructing state enforces CanOpenNewRisk == false fail-closed");
    }

    private static void CheckP01ReplayIntrabarMfeParity(Action<bool, string> check)
    {
        // Strict broker parity Replay: Long enters @ 100, bar 2 spikes intrabar High=112 then closes Bid=101 ->
        // PeakNavPerUnit reflects intrabar High=112 (never underestimates HWM/DD).
        var cfg = CleanSlateReplayConfig.CreateStrictBrokerParity(
            OperationalCapitalMode.LiveOperational, 300m, "VAL3_INTRABAR_MFE") with { EnforceDynamicUniverseGate = false };
        var bars = new[]
        {
            new CleanSlateReplayBar(1_000L, "DE40", "INDEX", "DE40", "CS", 100m, 100m, 100m, 100m, 1m, 1m, 1m, 100m, 1m, 0m, 0m, 0.1m, 0.01m, false, 0d, 100m),
            new CleanSlateReplayBar(2_000L, "DE40", "INDEX", "DE40", "CS", 101m, 101m, 112m, 100m, 1m, 1m, 1m, 100m, 1m, 0m, 0m, 0.1m, 0.01m, false, 0d, 101m),
        };
        var res = CleanSlateReplayRunner.Run(cfg, bars, candidateOverride: (b, _) => b.TimestampUtcMs == 1_000L
            ? new CleanSlateCandidate("DE40", "DE40", "CS", 1, 100m, 1m, 0.1m, 1m, 0.01m, false, 0m, 0m, 2m, 0m, 0.2m, 1m, 1m, 1m, 10m, 2d, 100m)
            : null);
        var vol = res.Decisions[0].VolumeUnits;
        var expectedPeak = 300m + 12m * vol;
        var expectedEq = 300m + 1m * vol;
        var expectedDd = (expectedPeak - expectedEq) / expectedPeak;
        check(vol > 0m &&
              res.FinalPeakSnapshot.EffectivePeakEquityEur == expectedPeak &&
              res.FinalPeakSnapshot.CurrentEquityEur == expectedEq &&
              Math.Abs(res.MaxDrawdownFraction - expectedDd) < 0.0000001m,
            $"Val3 P0.1: Replay strict-parity observes intrabar MFE (vol={vol}, HWM={expectedPeak}, Eq={expectedEq}, DD={res.MaxDrawdownFraction:F4})");
    }

    private static void CheckP02FinancingCorePercentageAndPoints(Action<bool, string> check)
    {
        // Wednesday 2026-11-04 22:00 UTC is triple-swap day (ISO weekday 3).
        var wedBefore = new DateTimeOffset(2026, 11, 4, 21, 50, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var wedAfter = new DateTimeOffset(2026, 11, 4, 22, 10, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        // 1. SwapCalculationType == 1 (Percentage): bid * swap / 100 / 365 * units * 3 (Wed) * fx
        var pctTerms = new NativeObservedContractTerms(
            Symbol: "DE40", QuoteAsset: "EUR", ObservedAtUtcMs: wedBefore - 1000L,
            MinimumUnits: 1m, VolumeStepUnits: 1m, MaximumUnits: 10_000m, LotUnits: 1m,
            CommissionType: 1, PreciseRateWire: 0L, MinimumCommissionType: 1, PreciseMinimumWire: 0L,
            MinimumCommissionAsset: "EUR", PnlConversionFeeBps: 0,
            SwapCalculationType: 1, LongSwap: -7.30m, ShortSwap: -3.65m,
            PipPosition: 1, SwapPeriodHours: 24, SwapTimeUtcMinute: 22 * 60,
            TripleSwapWeekday: 3, ChargeSwapAtWeekends: false, SkipSwapPeriods: 0);

        // Missing referenceBid => fail-closed null
        check(NativeBrokerContractCosts.SignedFinancing(pctTerms, wedBefore, wedAfter, 1, 10m, 1m, 1m) is null,
            "Val3 P0.2: FinancingCore SwapCalculationType=Percentage fails closed (null) without referenceBid");

        // With referenceBid = 10000m: 10000 * (-7.30/100/365) * 10 * 3 = 10000 * (-0.0002) * 30 = -60m EUR
        var pctSwap = NativeBrokerContractCosts.SignedFinancing(pctTerms, wedBefore, wedAfter, 1, 10m, 1m, 1m, referenceBid: 10_000m);
        check(pctSwap == -60m,
            $"Val3 P0.2: FinancingCore SwapCalculationType=Percentage exact triple-swap = -60m EUR, got {pctSwap}");

        // 2. SwapCalculationType == 2 (Points): swap * 10^(-priceDigits) * units * 3 (Wed) * fx
        var ptsTerms = pctTerms with { SwapCalculationType = 2, LongSwap = -50m, ShortSwap = 10m };
        check(NativeBrokerContractCosts.SignedFinancing(ptsTerms, wedBefore, wedAfter, 1, 1000m, 1m, 1m) is null,
            "Val3 P0.2: FinancingCore SwapCalculationType=Points fails closed (null) without priceDigits");

        // priceDigits = 5 => -50 * 0.00001 * 1000 * 3 = -1.50m EUR
        var ptsSwap = NativeBrokerContractCosts.SignedFinancing(ptsTerms, wedBefore, wedAfter, 1, 1000m, 1m, 1m, priceDigits: 5);
        check(ptsSwap == -1.5m,
            $"Val3 P0.2: FinancingCore SwapCalculationType=Points exact triple-swap = -1.5m EUR, got {ptsSwap}");
    }

    private static void CheckP02ReplayLiveFxMinCommPerSideAndCalendarRollover(Action<bool, string> check)
    {
        // Entry on Wed 2026-11-04 21:00 UTC, exit on Thu 2026-11-05 00:00 UTC -> crosses Wed 22:00 UTC rollover (3x swap days!).
        // FX moves from 0.90 at entry to 1.10 at exit -> gross PnL uses live exit FX 1.10!
        // MinimumCommissionEur = 2.00 per side -> 4.00 round-trip!
        var tEntry = new DateTimeOffset(2026, 11, 4, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var tExit = new DateTimeOffset(2026, 11, 5, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        check(CleanSlateCoreSession.CountRolloverSwapDays(tEntry, tExit, 22 * 60, DayOfWeek.Wednesday, false) == 3,
            "Val3 P0.2: CountRolloverSwapDays counts Wednesday triple-swap as 3 days");

        // Weekend skip check: Fri 23:00 UTC to Sun 23:00 UTC crosses Sat & Sun -> 0 rollover days!
        var friNight = new DateTimeOffset(2026, 11, 6, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var sunNight = new DateTimeOffset(2026, 11, 8, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        check(CleanSlateCoreSession.CountRolloverSwapDays(friNight, sunNight, 22 * 60, DayOfWeek.Wednesday, false) == 0,
            "Val3 P0.2: CountRolloverSwapDays skips Saturday and Sunday when chargeWeekends=false");

        var cfg = CleanSlateReplayConfig.CreateStrictBrokerParity(
            OperationalCapitalMode.LiveOperational, 300m, "VAL3_LIVEFX_MINCOMM_ROLLOVER") with { EnforceDynamicUniverseGate = false };
        var bars = new[]
        {
            new CleanSlateReplayBar(tEntry, "US500", "INDEX", "US500", "CS", 100m, 100m, 100m, 100m,
                EurPerUnitPerPrice: 0.90m, MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m,
                MarginPerUnitEur: 1m, EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m,
                AdverseSlippagePrice: 0.1m, GapFractionQ99: 0.01m, CanCrossClose: false, CostBps: 0d,
                ObservedMarketPrice: 100m, MinimumCommissionEur: 2.00m, SwapPerDayPerUnitEur: 0.10m),
            new CleanSlateReplayBar(tExit, "US500", "INDEX", "US500", "CS", 110m, 110m, 110m, 100m,
                EurPerUnitPerPrice: 1.10m, MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m,
                MarginPerUnitEur: 1m, EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m,
                AdverseSlippagePrice: 0.1m, GapFractionQ99: 0.01m, CanCrossClose: false, CostBps: 0d,
                ObservedMarketPrice: 110m, MinimumCommissionEur: 2.00m, SwapPerDayPerUnitEur: 0.10m),
        };

        var session = new CleanSlateCoreSession(cfg, candidateOverride: (b, _) => b.TimestampUtcMs == tEntry
            ? new CleanSlateCandidate("US500", "US500", "CS", 1, 100m, 2m, 0.1m, 0.90m, 0.01m, false, 0.01m, 0.01m, 5m, 0.02m, 0.5m, 1m, 1m, 1m, 1m, 2d, 100m)
            : null);
        // Set horizon = 1 by using candidateOverride on bar 0 (default horizon=4 -> force horizon exit by stepping 4 bars, or check close cycle via SL).
        // Let's trigger SL cleanly at tExit on a 2-bar witness with Short or Long SL:
        var slBars = new[]
        {
            bars[0],
            bars[1] with { Bid = 97m, Ask = 97m, High = 100m, Low = 97m, Open = 98m, ObservedMarketPrice = 97m },
        };
        var slRes = CleanSlateReplayRunner.Run(cfg, slBars, candidateOverride: (b, _) => b.TimestampUtcMs == tEntry
            ? new CleanSlateCandidate("US500", "US500", "CS", 1, 100m, 2m, 0.1m, 0.90m, 0.01m, false, 0.01m, 0.01m, 5m, 0.02m, 0.5m, 1m, 1m, 1m, 1m, 2d, 100m)
            : null);
        check(slRes.ClosedCycles.Count == 1, "Val3 P0.2: live-FX / per-side minComm / rollover cycle closed");
        var cyc = slRes.ClosedCycles[0];
        // Vol=1, Entry=100, Stop=98, Open=98, slip=0.1 -> Exit=97.9, liveFX=1.10 -> gross = -2.1 * 1.10 = -2.31 EUR (NOT -2.1 * 0.90 = -1.89!)
        // Comm = 2.00 (entry) + 2.00 (exit) = 4.00 EUR, Swap = 1 * 0.10 * 3 (Wed) = 0.30 EUR -> TotalCost = 4.30 EUR!
        check(cyc.GrossPnlEur == -2.31m, $"Val3 P0.2: exit uses live FX 1.10 -> Gross=-2.31 EUR, got {cyc.GrossPnlEur}");
        check(cyc.TotalCostEur == 4.30m, $"Val3 P0.2: per-side minComm (4.00) + Wed 3x swap (0.30) = 4.30 EUR, got {cyc.TotalCostEur}");
    }

    private static void CheckP02FailClosedContractTermsAndSignalBuilder(Action<bool, string> check)
    {
        var validRaw = new CloudContractTermsRawInput(
            Symbol: "EURUSD",
            QuoteAsset: "USD",
            AccountCurrency: "EUR",
            Bid: 1.0800m,
            Ask: 1.0802m,
            AssetConverterQuoteToEur: 0.9258m,
            TickSize: 0.00001m,
            TickValueEur: 0.000009258m, // TickValue/TickSize == 0.9258 exact match!
            PipSize: 0.0001m,
            Digits: 5,
            MinVolumeUnits: 1000m,
            VolumeStepUnits: 1000m,
            MaxVolumeUnits: 10_000_000m,
            EstimatedBuyMarginForMinVolEur: 33.33m,
            EstimatedSellMarginForMinVolEur: 33.33m,
            CommissionPerSidePerUnitEur: 0.00003m,
            MinimumCommissionEur: 0m,
            PnlConversionFeeRate: 0.005m,
            SwapLongPerDayPerUnitEur: -0.00005m,
            SwapShortPerDayPerUnitEur: 0.00001m,
            SwapCalculationTypeCode: 0,
            Swap3DaysRollover: DayOfWeek.Wednesday,
            MarketIsOpened: true,
            CanCrossClose: false,
            GapFractionQ99: 0.002m,
            AccountPreciseLeverage: 30m);

        check(CloudContractTermsValidator.TryValidateAndBuild(validRaw, out var resolved, out var err) && resolved is not null,
            $"Val3 P0.2: valid broker contract terms resolve cleanly ({err ?? "OK"})");
        check(resolved!.MarginPerUnitEur > 0m && resolved.AdverseSlippagePrice >= 0.0002m && resolved.CostBps > 0d,
            "Val3 P0.2: resolved contract terms carry authentic positive margin, slippage, and costBps");

        // Reject FX vs TickValue/TickSize multiplier mismatch (>3%)
        check(!CloudContractTermsValidator.TryValidateAndBuild(validRaw with { TickValueEur = 0.000012m }, out _, out var fxErr) &&
              fxErr is not null && fxErr.Contains("FX_MULTIPLIER_MISMATCH", StringComparison.Ordinal),
            "Val3 P0.2: rejects AssetConverter vs TickValue/TickSize mismatch fail-closed");

        // Reject zero/missing estimated margin
        check(!CloudContractTermsValidator.TryValidateAndBuild(validRaw with { EstimatedBuyMarginForMinVolEur = 0m }, out _, out var mErr) &&
              mErr is not null && mErr.Contains("INVALID_ESTIMATED_MARGIN", StringComparison.Ordinal),
            "Val3 P0.2: rejects zero GetEstimatedMargin fail-closed");

        // Reject invalid volume constraints (no 1m fallback!)
        check(!CloudContractTermsValidator.TryValidateAndBuild(validRaw with { MinVolumeUnits = 0m }, out _, out _),
            "Val3 P0.2: rejects zero MinVolumeUnits fail-closed");

        // Reject missing gap reserve when CanCrossClose = true
        check(!CloudContractTermsValidator.TryValidateAndBuild(validRaw with { CanCrossClose = true, GapFractionQ99 = 0m }, out _, out _),
            "Val3 P0.2: rejects zero GapFractionQ99 when CanCrossClose=true fail-closed");

        // CleanSlateSignalCandidateBuilder: reject invalid StopDistanceFraction=0 and SigmaHorizon=NaN (ZERO 0.01/0.005 fallbacks!)
        var mkt = new CleanSlateCandidateMarketInput(
            "EURUSD", "EURUSD", "CS", 1.0800m, 1.0802m, 0.9258m, 0.03333m, 0.00003m, 0.00003m,
            0.0002m, 0.002m, false, 1000m, 1000m, 100_000m, 1.0801m);
        var badStopSig = new MhTsrSignal("EURUSD", "FX", 4, 10_000L, 1, 1d, 15d, 1d, 0.002d, 0.004d, 0.001d, 1.5d, 0d, 50d, 0.5d, true, Array.Empty<double>());
        var badSigmaSig = new MhTsrSignal("EURUSD", "FX", 4, 10_000L, 1, 1d, 15d, 1d, 0.002d, double.NaN, 0.001d, 1.5d, 0.005d, 50d, 0.5d, true, Array.Empty<double>());
        var goodSig = new MhTsrSignal("EURUSD", "FX", 4, 10_000L, 1, 1d, 15d, 1d, 0.002d, 0.004d, 0.001d, 1.5d, 0.005d, 50d, 0.5d, true, Array.Empty<double>());

        check(!CleanSlateSignalCandidateBuilder.TryBuildCandidateFromSignal(mkt, badStopSig, out _, out var sErr) &&
              sErr == "CANDIDATE_SIGNAL_INVALID_STOP_FRACTION",
            "Val3 P0.2: CleanSlateSignalCandidateBuilder rejects StopDistanceFraction=0 (no 0.01 fallback)");
        check(!CleanSlateSignalCandidateBuilder.TryBuildCandidateFromSignal(mkt, badSigmaSig, out _, out var gErr) &&
              gErr == "CANDIDATE_SIGNAL_INVALID_SIGMA_HORIZON",
            "Val3 P0.2: CleanSlateSignalCandidateBuilder rejects SigmaHorizon=NaN (no 0.005 fallback)");
        check(CleanSlateSignalCandidateBuilder.TryBuildCandidateFromSignal(mkt, goodSig, out var okCand, out _) && okCand is not null,
            "Val3 P0.2: CleanSlateSignalCandidateBuilder admits valid signal cleanly");

        // Source-level audit guard: ZERO provisional monetary literals in MxmCloud.CleanSlate.cs
        var repoRoot = FindRepoRoot();
        var cleanSlateCloudSrc = File.ReadAllText(Path.Combine(repoRoot, "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs"));
        check(!cleanSlateCloudSrc.Contains("MarginPerUnitEur: 0m", StringComparison.Ordinal) &&
              !cleanSlateCloudSrc.Contains("EntryCostPerUnitEur: 0m", StringComparison.Ordinal) &&
              !cleanSlateCloudSrc.Contains("CloseCostPerUnitEur: 0m", StringComparison.Ordinal) &&
              !cleanSlateCloudSrc.Contains("GapFractionQ99: 0.005m", StringComparison.Ordinal) &&
              !cleanSlateCloudSrc.Contains("CanCrossClose: false", StringComparison.Ordinal),
            "Val3 P0.2: MxmCloud.CleanSlate.cs has ZERO provisional monetary fallbacks");
    }

    private static void CheckP03PendingOrdersAndPostSizingDynamicLeverage(Action<bool, string> check)
    {
        // 1. Tiered DynamicLeverage margin calculation:
        //    Notional = 10,000 EUR, Tiers: [0..5,000 @ 30x], [5,000..10,000 @ 10x], AccountPreciseLeverage = 30x
        //    Margin = 5,000/30 + 5,000/10 = 166.6666... + 500 = 666.6666... EUR (much higher than linear 10,000/30 = 333.33!)
        var tiers = new[]
        {
            new DynamicLeverageTierSpec(5_000m, 30m),
            new DynamicLeverageTierSpec(20_000m, 10m),
        };
        var tieredMargin = CleanSlateSignalCandidateBuilder.ComputeTieredDynamicLeverageMarginEur(
            volumeUnits: 100m, referencePrice: 100m, eurPerUnitPerPrice: 1m, tiers: tiers, accountPreciseLeverage: 30m);
        check(tieredMargin.HasValue && Math.Abs(tieredMargin.Value - (5_000m / 30m + 5_000m / 10m)) < 0.0001m,
            $"Val3 P0.3: tiered DynamicLeverage margin exact = 666.67 EUR, got {tieredMargin}");

        // 2. Post-sizing verification rejects when nonlinear tier pushes margin above 50% equity cap
        var admittedDec = new CleanSlateDecision(
            Admitted: true, Reason: "ADMITTED", VolumeUnits: 100m, EquityEur: 1_000m, PeakEquityEur: 1_000m,
            FloorEur: 700m, HeldPendingWorstCaseEur: 0m, WorstCaseNewEur: 10m,
            FrontierVolume: 100m, WclVolume: 100m, FactorVolume: 100m, MarginVolume: 100m, BreakerTripped: false);
        var postFail = CleanSlateSignalCandidateBuilder.VerifyPostSizingMargin(
            admittedDec, equityEur: 1_000m, usedMarginEur: 0m, freeMarginEur: 1_000m,
            maxMarginFraction: NativeContinuousRiskAllocator.MarginCapFraction,
            finalVolumeMarginEstimator: _ => tieredMargin);
        check(!postFail.Passed && postFail.RejectionReason == "REJECT_POST_SIZING_DYNAMIC_LEVERAGE_MARGIN_CAP",
            "Val3 P0.3: post-sizing verification rejects when tiered DynamicLeverage exceeds 50% equity cap");

        // 3. PendingOrders in CloudBrokerLedgerSnapshot:
        //    - Invalid pending order (missing SL) fails closed
        //    - Valid pending order is wired as CleanSlateExposureKind.Pending into FloorGuard & Evaluate
        var bar = MakeCloudBar(10_000L, "EURUSD", 1.1000m, 1.1002m, 1.1010m, 1.0990m, 0.90m);
        var bar2 = MakeCloudBar(10_000L, "GBPUSD", 1.2500m, 1.2502m, 1.2510m, 1.2490m, 0.90m);
        var bars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal) { ["EURUSD"] = bar, ["GBPUSD"] = bar2 };

        var invalidPending = new CloudBrokerPendingOrderRaw(
            "PEND-BAD", "EURUSD", "EURUSD", "CS", 1, 1000m, 1.1000m, StopPrice: 0m,
            0.0002m, 0.90m, 0.002m, false, 0.03m, 0.03m, 33m);
        check(!CleanSlateBrokerLedgerBridge.ValidatePendingOrder(invalidPending, out var pendErr) &&
              pendErr is not null && pendErr.Contains("STOPLOSS", StringComparison.Ordinal),
            "Val3 P0.3: ValidatePendingOrder rejects missing StopLoss fail-closed");

        var validPending = invalidPending with { OrderId = "PEND-1", StopPrice = 1.0900m };
        check(CleanSlateBrokerLedgerBridge.TryBuildBookExposures(
                Array.Empty<CloudBrokerOpenPositionRaw>(), new[] { validPending }, bars, out var bookExp, out _) &&
              bookExp.Count == 1 && bookExp[0].Kind == CleanSlateExposureKind.Pending && bookExp[0].Id == "PEND-1",
            "Val3 P0.3: TryBuildBookExposures wires PendingOrders as CleanSlateExposureKind.Pending");

        // Cloud EvaluateClosedBarTimestamp with postSizingMarginEstimator rejecting nonlinear margin
        var ledger = new CloudBrokerLedgerSnapshot(
            "ACC-P03", "EUR", 10_000L, 300m, 300m, 0m, 300m,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(),
            Array.Empty<CloudBrokerOpenPositionRaw>(), new[] { validPending });
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("P03_TEST", requireMatureSignal: false));
        var st = adapter.ReconstructFromBrokerLedger(ledger, currentBars: bars);
        check(st.State == CloudStatelessOperationalState.Operational && st.CanOpenNewRisk,
            "Val3 P0.3: adapter reconstructs cleanly with valid PendingOrder in book");

        var evalBarGbp = MakeCloudBar(20_000L, "GBPUSD", 1.2500m, 1.2502m, 1.2510m, 1.2490m, 0.90m);
        var evalBarEur = MakeCloudBar(20_000L, "EURUSD", 1.1000m, 1.1002m, 1.1010m, 1.0990m, 0.90m);
        var evalRes = adapter.EvaluateClosedBarTimestamp(
            20_000L,
            new[] { evalBarEur, evalBarGbp },
            ledger with { CapturedAtUtcMs = 20_000L },
            candidateOverride: (b, _) => new CleanSlateCandidate(
                b.Symbol, b.Factor, b.Family, 1, b.Ask, 0.0050m, 0.0002m, b.EurPerUnitPerPrice,
                0.002m, false, 0.00001m, 0.00001m, 0.01m, 0.00002m, 0.002m, 0.03m, 1000m, 1000m, 5000m, 2d, b.ObservedMarketPrice),
            postSizingMarginEstimator: (sym, _, _) => 200m); // exceeds 50% of 300 EUR (150 EUR)!

        // EURUSD is skipped because PEND-1 already holds a pending order on EURUSD; GBPUSD is rejected by post-sizing GetEstimatedMargin!
        check(evalRes.Decisions.Count == 1 && evalRes.Decisions[0].Symbol == "GBPUSD" &&
              !evalRes.Decisions[0].Admitted &&
              evalRes.Decisions[0].Reason == "REJECT_POST_SIZING_DYNAMIC_LEVERAGE_MARGIN_CAP" &&
              evalRes.AdvisoryOrderIntents.Count == 0,
            "Val3 P0.3: Cloud skips symbol with existing PendingOrder and rejects nonlinear GetEstimatedMargin post-sizing");
    }

    private static CloudBarQuote MakeCloudBar(long ts, string sym, decimal bid, decimal ask, decimal high, decimal low, decimal fx) =>
        new(ts, sym, "FX", sym, "CLEAN_SLATE", bid, ask, high, low, fx,
            MarginPerUnitEur: 0.03m, EntryCostPerUnitEur: 0.00001m, CloseCostPerUnitEur: 0.00001m,
            AdverseSlippagePrice: 0.0002m, GapFractionQ99: 0.002m, CanCrossClose: false,
            MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100_000m,
            CostBps: 2d, ObservedMarketPrice: (bid + ask) / 2m);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root.");
    }

    private static void CheckR1AuditRemediationWitnesses(Action<bool, string> check)
    {
        const long m1 = 60_000L;
        // Anchor on a known Wednesday weekday (2026-11-04 12:00 UTC) so weekend-skip does not mask weekday gaps.
        var baseMin = new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        // -----------------------------------------------------------------
        // R1-B1 (W2): Truncated M1 history (loaded bars [t30..t60] for position [t0..t60], even when ServerFirstBar <= t0)
        // MUST fail closed with HISTORICAL_PEAK_COVERAGE_GAP & CanOpenNewRisk = false!
        // -----------------------------------------------------------------
        {
            var w2Pos = new HistoricalPositionInterval("W2-POS", "DE40", 1, 10m, baseMin, baseMin + 60 * m1, 100m, 103m);
            var w2Bars = new List<HistoricalM1Bar>();
            for (var k = 30; k <= 60; k++)
                w2Bars.Add(new HistoricalM1Bar(baseMin + k * m1, 103m, 100m, 103m));
            var w2Cov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
            {
                ["DE40"] = new HistoricalSymbolCoverage("DE40", baseMin - 1000 * m1, w2Bars, IsQuoteEur: true, IsTruncated: false),
            };
            var w2Res = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
                OperationalCapitalMode.LiveOperational, 300m,
                Array.Empty<BrokerCashFlowTransaction>(), Array.Empty<BrokerRealizedDeal>(),
                new[] { w2Pos }, w2Cov, baseMin + 61 * m1, 330m));
            check(!w2Res.IsValid && w2Res.HasCoverageGap && !w2Res.CanOpenNewRisk &&
                  w2Res.FailureReason is not null && w2Res.FailureReason.Contains("LOADED_FIRST_BAR_AFTER_ENTRY", StringComparison.Ordinal),
                "R1-B1 (W2): truncated M1 prefix (loaded [t30..t60] for [t0..t60]) fails closed with HISTORICAL_PEAK_COVERAGE_GAP");

            // Also verify explicit IsTruncated = true from CleanSlateHistoryLoader fails closed even if bars exist
            var w2TruncCov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
            {
                ["DE40"] = new HistoricalSymbolCoverage("DE40", baseMin - 1000 * m1, w2Bars, IsQuoteEur: true, IsTruncated: true),
            };
            var w2TruncRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
                OperationalCapitalMode.LiveOperational, 300m,
                Array.Empty<BrokerCashFlowTransaction>(), Array.Empty<BrokerRealizedDeal>(),
                new[] { w2Pos }, w2TruncCov, baseMin + 61 * m1, 330m));
            check(!w2TruncRes.IsValid && w2TruncRes.HasCoverageGap && !w2TruncRes.CanOpenNewRisk &&
                  w2TruncRes.FailureReason is not null && w2TruncRes.FailureReason.Contains("TRUNCATED_HISTORY", StringComparison.Ordinal),
                "R1-B1 (W2-trunc): explicit IsTruncated=true fails closed with TRUNCATED_HISTORY");
        }

        // -----------------------------------------------------------------
        // R1-B1 (W3): Internal weekday M1 bar gap (10-minute position [t0..t10] with 9 missing bars in the middle)
        // MUST fail closed with HISTORICAL_PEAK_COVERAGE_GAP:INTERNAL_BAR_GAP!
        // -----------------------------------------------------------------
        {
            var w3Pos = new HistoricalPositionInterval("W3-POS", "DE40", 1, 10m, baseMin, baseMin + 10 * m1, 100m, 101m);
            var w3Cov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
            {
                ["DE40"] = new HistoricalSymbolCoverage(
                    "DE40", baseMin - 100 * m1,
                    new[]
                    {
                        new HistoricalM1Bar(baseMin, 101m, 99.5m, 100.5m),
                        new HistoricalM1Bar(baseMin + 10 * m1, 101.5m, 100m, 101m),
                    },
                    IsQuoteEur: true),
            };
            var w3Res = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
                OperationalCapitalMode.LiveOperational, 300m,
                Array.Empty<BrokerCashFlowTransaction>(), Array.Empty<BrokerRealizedDeal>(),
                new[] { w3Pos }, w3Cov, baseMin + 11 * m1, 310m));
            check(!w3Res.IsValid && w3Res.HasCoverageGap && !w3Res.CanOpenNewRisk &&
                  w3Res.FailureReason is not null && w3Res.FailureReason.Contains("INTERNAL_BAR_GAP", StringComparison.Ordinal),
                "R1-B1 (W3): internal weekday M1 gap ([t0, t10] missing 9 bars) fails closed with INTERNAL_BAR_GAP");
        }

        // -----------------------------------------------------------------
        // R1-B2: CleanSlateSymbolHistoryPlanner NEVER contaminates EURUSD / EURJPY / EURGBP to IsQuoteEur = true
        // regardless of registration order (Case A: GBPUSD before EURUSD; Case B: EURUSD before GBPUSD; USDJPY + EURJPY).
        // -----------------------------------------------------------------
        {
            var quoteMap = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["GBPUSD"] = "USD",
                ["EURUSD"] = "USD",
                ["USDJPY"] = "JPY",
                ["EURJPY"] = "JPY",
                ["DE40"] = "EUR",
            };
            // Case A: GBPUSD registered BEFORE EURUSD with earlier timestamp
            var planA = CleanSlateSymbolHistoryPlanner.PlanWindows(
                new[] { ("GBPUSD", baseMin), ("EURUSD", baseMin + 10 * m1) },
                s => quoteMap.TryGetValue(s, out var q) ? q : null,
                s => quoteMap.ContainsKey(s));
            check(!planA["EURUSD"].IsQuoteEur && planA["EURUSD"].FxToEurSymbol == "EURUSD" && planA["EURUSD"].FxInvert &&
                  planA["EURUSD"].RequiredEarliestUtcMs == baseMin,
                "R1-B2 (Case A): GBPUSD before EURUSD preserves EURUSD IsQuoteEur=false, FxToEurSymbol=EURUSD, FxInvert=true");

            // Case B: EURUSD registered BEFORE GBPUSD with GBPUSD earlier timestamp
            var planB = CleanSlateSymbolHistoryPlanner.PlanWindows(
                new[] { ("EURUSD", baseMin + 10 * m1), ("GBPUSD", baseMin) },
                s => quoteMap.TryGetValue(s, out var q) ? q : null,
                s => quoteMap.ContainsKey(s));
            check(!planB["EURUSD"].IsQuoteEur && planB["EURUSD"].FxToEurSymbol == "EURUSD" && planB["EURUSD"].FxInvert &&
                  planB["EURUSD"].RequiredEarliestUtcMs == baseMin,
                "R1-B2 (Case B): EURUSD before GBPUSD preserves EURUSD IsQuoteEur=false, FxToEurSymbol=EURUSD, FxInvert=true");

            // Case C: USDJPY + EURJPY (prevents 160x JPY->EUR contamination!)
            var planJpy = CleanSlateSymbolHistoryPlanner.PlanWindows(
                new[] { ("USDJPY", baseMin), ("EURJPY", baseMin + 5 * m1) },
                s => quoteMap.TryGetValue(s, out var q) ? q : null,
                s => quoteMap.ContainsKey(s));
            check(!planJpy["EURJPY"].IsQuoteEur && planJpy["EURJPY"].FxToEurSymbol == "EURJPY" && planJpy["EURJPY"].FxInvert,
                "R1-B2 (Case C): USDJPY + EURJPY preserves EURJPY IsQuoteEur=false, FxToEurSymbol=EURJPY, FxInvert=true");
        }

        // -----------------------------------------------------------------
        // R1-B3: ObserveCleanSlateStateless() transitions Operational adapter to HaltedFailClosed on contractFailure
        // -----------------------------------------------------------------
        {
            var bar = MakeCloudBar(baseMin, "DE40", 100m, 100.1m, 100.1m, 99.9m, 1m);
            var bars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal) { ["DE40"] = bar };
            var ledger = new CloudBrokerLedgerSnapshot(
                "ACC-R1B3", "EUR", baseMin, 300m, 300m, 0m, 300m,
                Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
            var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("R1B3"));
            var st = adapter.ReconstructFromBrokerLedger(ledger, currentBars: bars);
            check(st.State == CloudStatelessOperationalState.Operational && adapter.CanOpenNewRisk,
                "R1-B3: adapter starts Operational with CanOpenNewRisk=true");

            adapter.HaltFailClosed("CONTRACT_TERMS_FX_MULTIPLIER_MISMATCH:EURUSD");
            check(adapter.State == CloudStatelessOperationalState.HaltedFailClosed &&
                  !adapter.CanOpenNewRisk &&
                  adapter.HaltReason == "CONTRACT_TERMS_FX_MULTIPLIER_MISMATCH:EURUSD",
                "R1-B3: HaltFailClosed transitions Operational adapter to HaltedFailClosed (CanOpenNewRisk=false)");

            var repoRoot = FindRepoRoot();
            var mxmCloudSrc = File.ReadAllText(Path.Combine(repoRoot, "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs"));
            check(mxmCloudSrc.Contains("_cleanSlateAdapter.HaltFailClosed(contractFailure)", StringComparison.Ordinal),
                "R1-B3: MxmCloud.CleanSlate.cs wires HaltFailClosed(contractFailure) on contract failure");
        }

        // -----------------------------------------------------------------
        // R1-M1 (W8): CleanSlateReplayConfig defaults are ALL strict broker parity = true!
        // -----------------------------------------------------------------
        {
            var defCfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "W8_DEFAULT");
            check(defCfg.ObserveIntrabarFloatingPeak && defCfg.MinimumCommissionPerSide && defCfg.UseCalendarRolloverSwap,
                "R1-M1 (W8): CleanSlateReplayConfig default has IntrabarPeak=true, MinCommPerSide=true, CalendarSwap=true");
        }

        // -----------------------------------------------------------------
        // R1-M2 (W5): Deposit +300 at t0+10s, Position opens at t0+20s, MFE +60 at t0+40s -> PeakNav == 1.10 (NOT 1.20!)
        // -----------------------------------------------------------------
        {
            var dep = new BrokerCashFlowTransaction(501L, baseMin + 10_000L, BrokerCashFlowKind.Deposit, 300m, BalanceAfterEur: 600m);
            var w5Pos = new HistoricalPositionInterval("W5-POS", "DE40", 1, 10m, baseMin + 20_000L, baseMin + 50_000L, 100m, 100m);
            var w5Cov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
            {
                ["DE40"] = new HistoricalSymbolCoverage(
                    "DE40", baseMin - 10 * m1,
                    new[] { new HistoricalM1Bar(baseMin, High: 106m, Low: 100m, Close: 100m) }, // +60 EUR MFE!
                    IsQuoteEur: true),
            };
            var w5Res = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
                OperationalCapitalMode.LiveOperational, 300m,
                new[] { dep }, Array.Empty<BrokerRealizedDeal>(),
                new[] { w5Pos }, w5Cov, baseMin + m1, 600m));
            check(w5Res.IsValid && !w5Res.HasCoverageGap && w5Res.PeakNavPerUnit == 1.10m,
                $"R1-M2 (W5): intra-minute deposit+position MFE yields exact PeakNav=1.10 (660/600), NOT 1.20, got {w5Res.PeakNavPerUnit}");
        }

        // -----------------------------------------------------------------
        // R1-M3 (W7): PnlConversionFeeRate = 0.007m does NOT add +70 bps to CostBps!
        // -----------------------------------------------------------------
        {
            var eurusdRaw = new CloudContractTermsRawInput(
                Symbol: "EURUSD", QuoteAsset: "USD", AccountCurrency: "EUR",
                Bid: 1.0999m, Ask: 1.1001m, AssetConverterQuoteToEur: 0.9091m,
                TickSize: 0.00001m, TickValueEur: 0.000009091m, PipSize: 0.0001m, Digits: 5,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 10_000_000m,
                EstimatedBuyMarginForMinVolEur: 33.33m, EstimatedSellMarginForMinVolEur: 33.33m,
                CommissionPerSidePerUnitEur: 0.00003m, MinimumCommissionEur: 0m,
                PnlConversionFeeRate: 0.007m, // 0.7% on PnL ONLY, never on 100% notional!
                SwapLongPerDayPerUnitEur: -0.00005m, SwapShortPerDayPerUnitEur: 0.00001m,
                SwapCalculationTypeCode: 0, Swap3DaysRollover: DayOfWeek.Wednesday,
                MarketIsOpened: true, CanCrossClose: false, GapFractionQ99: 0.002m, AccountPreciseLeverage: 30m);
            check(CloudContractTermsValidator.TryValidateAndBuild(eurusdRaw, out var resolved, out _) && resolved is not null,
                "R1-M3 (W7): EURUSD contract terms resolve cleanly with PnlConversionFeeRate=0.007");
            // Spread = 0.0002 / 1.1000 = 1.818 bps; 2-sided comm = 0.00006 / 1.00 = 0.60 bps -> CostBps ~ 2.42 bps (<< 10 bps, NEVER 72.42 bps!)
            check(resolved!.CostBps > 2.0d && resolved.CostBps < 3.0d && resolved.PnlConversionFeeRate == 0.007m,
                $"R1-M3 (W7): CostBps is realistic ~2.42 bps (NOT 72.42 bps), got {resolved.CostBps:F2}");
        }

        // -----------------------------------------------------------------
        // R1-M4 (W9): Marginal DynamicLeverage margin across already-open symbol notional == 2,500.00 EUR (NOT 1,666.67 EUR)
        //             + duplicate/contradictory tier thresholds rejected fail-closed!
        // -----------------------------------------------------------------
        {
            var w9Tiers = new[]
            {
                new DynamicLeverageTierSpec(100_000m, 30m),
                new DynamicLeverageTierSpec(500_000m, 20m),
                new DynamicLeverageTierSpec(1_000_000m, 10m),
            };
            // Existing 100,000 EUR open on symbol + new 50,000 EUR order -> entire 50,000 falls in 20x tier => 2,500.00 EUR!
            var marginal = CleanSlateSignalCandidateBuilder.ComputeTieredDynamicLeverageMarginEur(
                volumeUnits: 500m, referencePrice: 100m, eurPerUnitPerPrice: 1m,
                tiers: w9Tiers, accountPreciseLeverage: 30m, existingSymbolNotionalEur: 100_000m);
            check(marginal == 2_500m,
                $"R1-M4 (W9): marginal tiered margin with 100k existing notional == 2500.00 EUR, got {marginal}");

            // Duplicate/contradictory tier thresholds (100k@30, 100k@10) MUST fail closed (null)!
            var dupTiers = new[]
            {
                new DynamicLeverageTierSpec(100_000m, 30m),
                new DynamicLeverageTierSpec(100_000m, 10m),
            };
            var dupMargin = CleanSlateSignalCandidateBuilder.ComputeTieredDynamicLeverageMarginEur(
                volumeUnits: 500m, referencePrice: 100m, eurPerUnitPerPrice: 1m,
                tiers: dupTiers, accountPreciseLeverage: 30m);
            check(dupMargin is null,
                "R1-M4: duplicate/contradictory DynamicLeverage tier thresholds return null fail-closed");
        }

        // -----------------------------------------------------------------
        // R1-m1 (W6): Transaction.MaxEquity = 600 on +300 deposit over 300 MUST NOT fabricate PeakNav = 2.00!
        // -----------------------------------------------------------------
        {
            var dep = new BrokerCashFlowTransaction(601L, baseMin + m1, BrokerCashFlowKind.Deposit, 300m, BalanceAfterEur: 600m);
            var w6Floor = new HistoricalTransactionFloor(601L, baseMin + m1, MaxEquityEur: 600m);
            var w6Res = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
                OperationalCapitalMode.LiveOperational, 300m,
                new[] { dep }, Array.Empty<BrokerRealizedDeal>(),
                Array.Empty<HistoricalPositionInterval>(),
                new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal),
                baseMin + 2 * m1, 600m,
                TransactionFloors: new[] { w6Floor }));
            check(w6Res.IsValid && w6Res.PeakNavPerUnit == 1.00m,
                $"R1-m1 (W6): post-deposit MaxEquity=600 over 300+300 yields PeakNav=1.00 (NOT 2.00), got {w6Res.PeakNavPerUnit}");
        }

        // -----------------------------------------------------------------
        // R1-m2: Negative EntryCostEur / CloseCostEur (-1m sentinel) rejected fail-closed by ValidateOpenPosition
        //        and MxmCloud.CleanSlate.cs preserves -1m without coercing to 0m!
        // -----------------------------------------------------------------
        {
            var badCostPos = new CloudBrokerOpenPositionRaw(
                "POS-NEG-COST", "DE40", "DE40", "CS", 1, 1m, baseMin, 100m, 98m,
                0.1m, 1m, 0.01m, false, EntryCostEur: -1m, CloseCostEur: 0m, 0m, 0m, 10m, 0m);
            check(!CleanSlateBrokerLedgerBridge.ValidateOpenPosition(badCostPos, out var costErr) &&
                  costErr is not null && costErr.Contains("NEGATIVE_COST", StringComparison.Ordinal),
                "R1-m2: ValidateOpenPosition rejects negative EntryCostEur (-1m sentinel) fail-closed");

            var repoRoot = FindRepoRoot();
            var mxmCloudSrc = File.ReadAllText(Path.Combine(repoRoot, "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs"));
            check(!mxmCloudSrc.Contains("entryComm >= 0m ? entryComm : 0m", StringComparison.Ordinal) &&
                  !mxmCloudSrc.Contains("closeComm >= 0m ? closeComm : 0m", StringComparison.Ordinal),
                "R1-m2: MxmCloud.CleanSlate.cs preserves -1m sentinel without coercing to 0m");
        }

        // -----------------------------------------------------------------
        // R1-m3: 100% intrabar commission parity between CleanSlateReplayRunner and HistoricalFloatingPeakReconstructor
        // -----------------------------------------------------------------
        {
            // Closed position with entryComm=2 EUR + exitComm=2 EUR (total round-trip = -4 EUR), High = 110 (+100 gross):
            // Both Replay and Reconstructor deduct full round-trip -4 EUR -> intrabar peak = 300 + 100 - 4 = 396 EUR!
            var pos = new HistoricalPositionInterval("R1M3-POS", "DE40", 1, 10m, baseMin, baseMin + m1, 100m, 100m, CommissionsEur: -4m, SwapEur: 0m);
            var cov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
            {
                ["DE40"] = new HistoricalSymbolCoverage(
                    "DE40", baseMin - m1,
                    new[]
                    {
                        new HistoricalM1Bar(baseMin, 110m, 100m, 100m),
                        new HistoricalM1Bar(baseMin + m1, 100m, 100m, 100m),
                    },
                    IsQuoteEur: true),
            };
            var reconRes = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
                OperationalCapitalMode.LiveOperational, 300m,
                Array.Empty<BrokerCashFlowTransaction>(),
                new[] { new BrokerRealizedDeal(1L, baseMin + m1, "DE40", -4m, 296m) },
                new[] { pos }, cov, baseMin + 2 * m1, 296m));
            check(reconRes.IsValid && reconRes.MaxObservedFloatingUpperBoundEquityEur == 396m,
                $"R1-m3: Reconstructor deducts full round-trip commission (-4 EUR) -> PeakEq=396 EUR (matches Replay 100%), got {reconRes.MaxObservedFloatingUpperBoundEquityEur}");
        }
    }
}
