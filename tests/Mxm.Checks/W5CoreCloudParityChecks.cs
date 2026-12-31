// MXM Wave 5 Core-Replay-Cloud Parity Adversarial Regression Checks.
// Covers SEM-M2 (Cloud causal swap 3x Wed, MinimumCommissionEur intrabar, real AssetClass & FactorRiskCap),
// SEM-M3 + P1 swap (Replay Bid/Ask stop-loss triggers + causal swap parity),
// SEM-M4 (deterministic post-decision / pre-fill revalidation across Core, Replay, Cloud),
// and P1 (PnlConversionFeeRate wired in DynamicUniverseEligibilityEngine).
// Synthetic checks only; ZERO live/demo orders, ZERO LocalStorage.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

public static class W5CoreCloudParityChecks
{
    private const long HourMs = 3_600_000L;

    public static void Run(Action<bool, string> check)
    {
        TestSemM2TaxonomyAndFactorRiskCap(check);
        TestSemM2CloudCausalSwapAndTripleWedParity(check);
        TestSemM2CloudMinimumCommissionIntrabar(check);
        TestSemM3ReplayBidAskStopTriggers(check);
        TestSemM3ReplayCausalSwapParity(check);
        TestSemM4FillRevalidationCoreReplayCloud(check);
        TestP1PnlConversionFeeRateEligibility(check);
        TestR2AuditWitnesses(check);
    }

    private static CloudBrokerLedgerSnapshot MakeFreshLedger(long ts, decimal equityEur = 300m)
    {
        const string binding = "pepperstone:W5-TEST";
        return new CloudBrokerLedgerSnapshot(
            AccountBinding: binding,
            Currency: "EUR",
            CapturedAtUtcMs: ts,
            BalanceEur: equityEur,
            EquityEur: equityEur,
            MarginEur: 0m,
            FreeMarginEur: equityEur,
            CashFlows: Array.Empty<CloudBrokerCashFlowRaw>(),
            ClosedDeals: Array.Empty<CloudBrokerDealRaw>(),
            OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>(),
            PendingOrders: Array.Empty<CloudBrokerPendingOrderRaw>());
    }

    private static CloudBarQuote MakeCloudBar(
        long ts,
        string symbol,
        decimal bid,
        decimal ask,
        decimal minCommEur = 0m,
        decimal swapPerDayPerUnitEur = 0m,
        decimal marginPerUnitEur = 0.03m,
        decimal eurPerUnitPerPrice = 0.90m,
        decimal minVol = 1000m,
        decimal stepVol = 1000m,
        decimal maxVol = 100000m,
        decimal entryCostPerUnitEur = 0.00003m,
        decimal closeCostPerUnitEur = 0.00003m,
        decimal pnlConvFeeRate = 0m)
    {
        var cls = PepperstoneSymbolTaxonomy.Classify(symbol);
        return new CloudBarQuote(
            TimestampUtcMs: ts,
            Symbol: symbol,
            AssetClass: cls.AssetClassName,
            Factor: cls.Factor,
            Family: "CLEAN_SLATE",
            Bid: bid,
            Ask: ask,
            High: ask + 0.0010m,
            Low: bid - 0.0010m,
            EurPerUnitPerPrice: eurPerUnitPerPrice,
            MarginPerUnitEur: marginPerUnitEur,
            EntryCostPerUnitEur: entryCostPerUnitEur,
            CloseCostPerUnitEur: closeCostPerUnitEur,
            AdverseSlippagePrice: Math.Max(0.0002m, bid * 0.0005m),
            GapFractionQ99: 0.005m,
            CanCrossClose: false,
            MinVolumeUnits: minVol,
            VolumeStepUnits: stepVol,
            MaxVolumeUnits: maxVol,
            CostBps: 2.0d,
            ObservedMarketPrice: (bid + ask) / 2m,
            MinimumCommissionEur: minCommEur,
            SwapPerDayPerUnitEur: swapPerDayPerUnitEur,
            PnlConversionFeeRate: pnlConvFeeRate,
            QuoteAsset: cls.QuoteCurrency);
    }

    private static void TestSemM2TaxonomyAndFactorRiskCap(Action<bool, string> check)
    {
        var eurUsd = PepperstoneSymbolTaxonomy.Classify("EURUSD");
        var gbpUsd = PepperstoneSymbolTaxonomy.Classify("GBPUSD");
        var usdJpy = PepperstoneSymbolTaxonomy.Classify("USDJPY");
        var xauUsd = PepperstoneSymbolTaxonomy.Classify("XAUUSD");
        var xagUsd = PepperstoneSymbolTaxonomy.Classify("XAGUSD");
        var xauEur = PepperstoneSymbolTaxonomy.Classify("XAUEUR");
        var us500 = PepperstoneSymbolTaxonomy.Classify("US500");
        var nas100 = PepperstoneSymbolTaxonomy.Classify("NAS100");
        var ger40 = PepperstoneSymbolTaxonomy.Classify("GER40");
        var ethUsd = PepperstoneSymbolTaxonomy.Classify("ETHUSD");
        var btcUsd = PepperstoneSymbolTaxonomy.Classify("BTCUSD");
        var crude = PepperstoneSymbolTaxonomy.Classify("SpotCrude");
        var ukoil = PepperstoneSymbolTaxonomy.Classify("UKOIL");

        check(eurUsd.AssetClass == PepperstoneAssetClass.FxMajor && eurUsd.Factor == "FX_USD" && !eurUsd.IsEurQuoted,
            "W5-SEM-M2: EURUSD classified as FX_MAJOR / FX_USD / non-EUR quoted");
        check(gbpUsd.Factor == "FX_USD" && usdJpy.Factor == "FX_USD",
            "W5-SEM-M2: GBPUSD and USDJPY share FX_USD risk factor with EURUSD");
        check(xauUsd.AssetClass == PepperstoneAssetClass.MetalCfd && xauUsd.Factor == "METALS" && xagUsd.Factor == "METALS",
            "W5-SEM-M2: XAUUSD and XAGUSD share METALS risk factor");
        check(xauEur.Factor == "METALS" && xauEur.IsEurQuoted,
            "W5-SEM-M2: XAUEUR is EUR-quoted METALS");
        check(us500.AssetClass == PepperstoneAssetClass.IndexCfd && us500.Factor == "EQUITY_INDEX" &&
              nas100.Factor == "EQUITY_INDEX" && ger40.Factor == "EQUITY_INDEX" && ger40.IsEurQuoted && !us500.IsEurQuoted,
            "W5-SEM-M2: US500, NAS100, GER40 share EQUITY_INDEX factor with accurate EUR/USD quote currency");
        check(ethUsd.AssetClass == PepperstoneAssetClass.CryptoCfd && ethUsd.Factor == "CRYPTO" && btcUsd.Factor == "CRYPTO",
            "W5-SEM-M2: ETHUSD and BTCUSD share CRYPTO factor");
        check(crude.AssetClass == PepperstoneAssetClass.EnergyCfd && crude.Factor == "ENERGY" && ukoil.Factor == "ENERGY",
            "W5-SEM-M2: SpotCrude and UKOIL share ENERGY factor");
        check(eurUsd.AssetClassName != "LIVE_BROKER" && eurUsd.Factor != "EURUSD" &&
              us500.AssetClassName != "LIVE_BROKER" && us500.Factor != "US500",
            "W5-SEM-M2: zero LIVE_BROKER placeholder and zero raw symbol Factor bypass");

        // End-to-end Cloud adapter test: EURUSD + GBPUSD share FX_USD -> second correlated symbol hits REJECT_FACTOR_CAP!
        // Room at 300 EUR = 300 - 216 = 84 EUR; FactorCap = 40% * 84 = 33.6 EUR.
        // Configure EURUSD min-lot WCL ~ 28 EUR (admitted on FX_USD) and GBPUSD min-lot WCL ~ 28 EUR (exceeds 33.6 EUR -> REJECT_FACTOR_CAP),
        // while XAUUSD (Factor = METALS, uncorrelated) with WCL ~ 28 EUR IS admitted!
        var t0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var adapter = new CleanSlateCloudStatelessAdapter(
            CleanSlateCloudConfig.CreateLiveOperational());
        var ledger = MakeFreshLedger(t0, 500m);
        var init = adapter.ReconstructFromBrokerLedger(ledger);
        check(init.State == CloudStatelessOperationalState.Operational, "W5-SEM-M2: Cloud adapter initialized");

        var bEur = MakeCloudBar(t0, "EURUSD", 1.1000m, 1.1002m, minVol: 1000m, stepVol: 1000m, maxVol: 1000m, marginPerUnitEur: 0.02m);
        var bGbp = MakeCloudBar(t0, "GBPUSD", 1.2500m, 1.2502m, minVol: 1000m, stepVol: 1000m, maxVol: 1000m, marginPerUnitEur: 0.02m);
        var bXau = MakeCloudBar(t0, "XAUUSD", 2000.00m, 2000.20m, minVol: 0.5m, stepVol: 0.5m, maxVol: 0.5m, eurPerUnitPerPrice: 0.90m, marginPerUnitEur: 20m);

        var res = adapter.EvaluateClosedBarTimestamp(
            t0,
            new[] { bEur, bGbp, bXau },
            ledger,
            candidateOverride: (bar, _) => new CleanSlateCandidate(
                Symbol: bar.Symbol,
                Factor: bar.Factor,
                Family: bar.Family,
                Direction: 1,
                ReferencePrice: bar.Ask,
                StopDistancePrice: bar.Symbol == "XAUUSD" ? 20m : 0.022m,
                AdverseSlippagePrice: bar.AdverseSlippagePrice,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice,
                GapFractionQ99: bar.GapFractionQ99,
                CanCrossClose: false,
                EntryCostPerUnitEur: bar.EntryCostPerUnitEur,
                CloseCostPerUnitEur: bar.CloseCostPerUnitEur,
                ExpectedGrossPerUnitEur: bar.Symbol == "XAUUSD" ? 15m : 0.020m,
                ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: bar.Symbol == "XAUUSD" ? 10m : 0.015m,
                MarginPerUnitEur: bar.MarginPerUnitEur,
                MinVolumeUnits: bar.MinVolumeUnits,
                VolumeStepUnits: bar.VolumeStepUnits,
                MaxVolumeUnits: bar.MaxVolumeUnits,
                ScoreLowerBound: 0.15d,
                ObservedMarketPrice: bar.ObservedMarketPrice));

        var dEur = res.Decisions.FirstOrDefault(d => d.Symbol == "EURUSD");
        var dGbp = res.Decisions.FirstOrDefault(d => d.Symbol == "GBPUSD");
        var dXau = res.Decisions.FirstOrDefault(d => d.Symbol == "XAUUSD");
        check(dEur is { Admitted: true }, $"W5-SEM-M2: EURUSD admitted on FX_USD (reason={dEur?.Reason})");
        // Val 1C (R3 v3 §6B): the fixed FX_USD factor cap (0.40 x room) is retired. Risk is the common-scenario sum (co-monotone,
        // no diversification credit) under E - sum WCL - WCL_new >= F + R: GBPUSD fits after EURUSD; the heavy XAUUSD min lot no
        // longer fits above the re-entry reserve once the book is non-empty (it is not "uncorrelated" credit any more).
        check(dGbp is { Admitted: true },
            $"W5-SEM-M2 (Val 1C): GBPUSD admitted after EURUSD - factor cap retired, common-scenario sum within F + R (reason={dGbp?.Reason})");
        check(dXau is { Admitted: false, Reason: NativeContinuousRiskAllocator.RejectReentryReserve },
            $"W5-SEM-M2 (Val 1C): XAUUSD refused by the re-entry reserve on a non-empty book, no diversification credit (reason={dXau?.Reason})");
    }

    private static void TestSemM2CloudCausalSwapAndTripleWedParity(Action<bool, string> check)
    {
        // Monday 2025-01-06 08:00 UTC + 4h (12:00 UTC) -> 0 rollovers (22:00 UTC not crossed)
        var monMorning = new DateTimeOffset(2025, 1, 6, 8, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        // Monday 2025-01-06 20:00 UTC + 24h -> crosses Mon 22:00 UTC -> 1 rollover day
        var monEve = new DateTimeOffset(2025, 1, 6, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        // Wednesday 2025-01-08 20:00 UTC + 24h -> crosses Wed 22:00 UTC -> 3 rollover days (3x Wed!)
        var wedEve = new DateTimeOffset(2025, 1, 8, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        // Friday 2025-01-10 23:00 UTC + 48h (Sun 23:00 UTC) -> Sat/Sun skipped -> 0 rollover days
        var friLate = new DateTimeOffset(2025, 1, 10, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        check(CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(0.01m, monMorning, 4) == 0m,
            "W5-SEM-M2: Intraday 4h without rollover accrues 0 swap");
        check(CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(0.01m, monEve, 24) == 0.01m,
            "W5-SEM-M2: Normal weekday overnight accrues 1x daily swap");
        check(CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(0.01m, wedEve, 24) == 0.03m,
            "W5-SEM-M2: Wednesday rollover accrues 3x daily swap (triple-swap Wednesday)");
        check(CausalFinancingCostEstimator.EstimateCausalAdverseSwapPerUnitEur(0.01m, friLate, 48) == 0m,
            "W5-SEM-M2: Weekend Saturday/Sunday rollovers skipped (0 swap days)");

        // Cloud adapter end-to-end: candidate with ExpectedGrossPerUnitEur = 0.0020m, cost = 0.0001m, swap/day = 0.0010m.
        // At 24h horizon: Monday swap = 1 * 0.0010 = 0.0010 (Net = +0.0009 > 0 -> ADMITTED);
        // Wednesday swap = 3 * 0.0010 = 0.0030 (Net = -0.0011 <= 0 -> REJECTED)!
        // Note: candidateOverride defaults horizon to 4 if sig is null; use 24h horizon via direct rollover check
        // by placing decision at 21:00 UTC with 4h horizon (crosses 22:00 UTC rollover!).
        var mon21 = new DateTimeOffset(2025, 1, 6, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var wed21 = new DateTimeOffset(2025, 1, 8, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        CloudEvaluatedDecision EvalAt(long ts)
        {
            var adp = new CleanSlateCloudStatelessAdapter(
                CleanSlateCloudConfig.CreateLiveOperational());
            var ldg = MakeFreshLedger(ts, 500m);
            adp.ReconstructFromBrokerLedger(ldg);
            var b = MakeCloudBar(ts, "EURUSD", 1.1000m, 1.1002m, swapPerDayPerUnitEur: 0.0010m, minVol: 1000m, stepVol: 1000m, maxVol: 1000m);
            var r = adp.EvaluateClosedBarTimestamp(ts, new[] { b }, ldg, candidateOverride: (bar, _) => new CleanSlateCandidate(
                Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: 1,
                ReferencePrice: bar.Ask, StopDistancePrice: 0.0050m, AdverseSlippagePrice: 0.0001m,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                ExpectedGrossPerUnitEur: 0.0020m, ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: 0.004m, MarginPerUnitEur: 0.02m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m,
                ScoreLowerBound: 0.10d, ObservedMarketPrice: bar.ObservedMarketPrice));
            return r.Decisions[0];
        }

        var dMon = EvalAt(mon21);
        var dWed = EvalAt(wed21);
        check(dMon.Admitted, $"W5-SEM-M2: Cloud admits candidate across Monday 22:00 rollover (1x swap; reason={dMon.Reason})");
        check(!dWed.Admitted, $"W5-SEM-M2: Cloud rejects same candidate across Wednesday 22:00 rollover (3x Wed swap kills net edge; reason={dWed.Reason})");
    }

    private static void TestSemM2CloudMinimumCommissionIntrabar(Action<bool, string> check)
    {
        // Room at 300 EUR = 84 EUR.
        // Symbol 1 (EURUSD, FX_USD) has MinimumCommissionEur = 45m (much larger than vol * 0.00003m = 0.03m).
        // When EURUSD is admitted, its accumulated intrabar exposure must carry CloseCostEur = 45m (not 0.03m!),
        // consuming ~50+ EUR of the 84 EUR DD room, so Symbol 2 (XAUUSD, METALS) needing 40 EUR WCL is REJECTED by DD room!
        // With MinimumCommissionEur = 0m, both fit easily in 84 EUR room.
        var t0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        CloudBarEvaluationResult RunPair(decimal minCommEur)
        {
            var adp = new CleanSlateCloudStatelessAdapter(
                CleanSlateCloudConfig.CreateLiveOperational() with { EnforceDynamicUniverseGate = false });
            var ldg = MakeFreshLedger(t0, 500m);
            adp.ReconstructFromBrokerLedger(ldg);
            var b1 = MakeCloudBar(t0, "EURUSD", 1.1000m, 1.1002m, minCommEur: minCommEur, minVol: 1000m, stepVol: 1000m, maxVol: 1000m, marginPerUnitEur: 0.01m);
            var b2 = MakeCloudBar(t0, "SpotCrude", 100.00m, 100.05m, minCommEur: 0m, minVol: 3m, stepVol: 3m, maxVol: 3m, eurPerUnitPerPrice: 0.90m, marginPerUnitEur: 1m);
            var b3 = MakeCloudBar(t0, "US500", 500.00m, 500.10m, minCommEur: 0m, minVol: 0.5m, stepVol: 0.5m, maxVol: 0.5m, eurPerUnitPerPrice: 0.90m, marginPerUnitEur: 10m);
            var b4 = MakeCloudBar(t0, "XAUUSD", 2000.00m, 2000.20m, minCommEur: 0m, minVol: 0.40m, stepVol: 0.40m, maxVol: 0.40m, eurPerUnitPerPrice: 0.90m, marginPerUnitEur: 10m);
            return adp.EvaluateClosedBarTimestamp(t0, new[] { b1, b2, b3, b4 }, ldg, candidateOverride: (bar, _) => new CleanSlateCandidate(
                Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: 1,
                ReferencePrice: bar.Ask,
                StopDistancePrice: bar.Symbol == "EURUSD" ? 0.0050m : (bar.Symbol == "SpotCrude" ? 5m : 80m),
                AdverseSlippagePrice: bar.AdverseSlippagePrice,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice,
                GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: bar.EntryCostPerUnitEur, CloseCostPerUnitEur: bar.CloseCostPerUnitEur,
                ExpectedGrossPerUnitEur: bar.Symbol == "EURUSD" ? 0.10m : (bar.Symbol == "SpotCrude" ? 5m : 45m),
                ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: bar.Symbol == "EURUSD" ? 0.01m : (bar.Symbol == "SpotCrude" ? 2m : 10m),
                MarginPerUnitEur: bar.MarginPerUnitEur,
                MinVolumeUnits: bar.MinVolumeUnits, VolumeStepUnits: bar.VolumeStepUnits, MaxVolumeUnits: bar.MaxVolumeUnits,
                ScoreLowerBound: 0.15d, ObservedMarketPrice: bar.ObservedMarketPrice));
        }

        var withoutMinComm = RunPair(0m);
        var withMinComm = RunPair(12m);
        // Val 1C: with the re-entry reserve the heavy XAUUSD min lot (R = its own min-lot WCL) is the 4th symbol and no longer fits
        // either way; the min-commission witness moves to US500, the last symbol that fits without the floor.
        var xauNoMin = withoutMinComm.Decisions.FirstOrDefault(d => d.Symbol == "US500");
        var xauWithMin = withMinComm.Decisions.FirstOrDefault(d => d.Symbol == "US500");
        check(xauNoMin is { Admitted: true }, $"W5-SEM-M2 (Val 1C): Without MinimumCommissionEur US500 still fits in DD room above F + R (us500={xauNoMin?.Reason})");
        check(xauWithMin is { Admitted: false, Reason: NativeContinuousRiskAllocator.RejectReentryReserve },
            $"W5-SEM-M2: Intrabar exposure carries MinimumCommissionEur floor, constraining 2nd symbol DD room (withMin=[{string.Join(",", withMinComm.Decisions.Select(d => $"{d.Symbol}:{d.Reason}"))}], noMin=[{string.Join(",", withoutMinComm.Decisions.Select(d => $"{d.Symbol}:{d.Reason}"))}])");
    }

    private static void TestSemM3ReplayBidAskStopTriggers(Action<bool, string> check)
    {
        var t0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        // Case A: Short position opened at Bid = 1.1000 with StopDistance = 0.0050 -> StopPrice = 1.1050.
        // Next bar has Bid High = 1.1045 (< 1.1050), Spread = 0.0010 -> Ask High = 1.1055 (>= 1.1050).
        // MUST trigger STOP_LOSS on Ask!
        var cfg = CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 500m, "W5_SEM_M3");
        int stepCount = 0;
        var shortSession = new CleanSlateCoreSession(cfg, candidateOverride: (bar, _) =>
        {
            if (stepCount++ > 0) return null;
            return new CleanSlateCandidate(
                Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: -1,
                ReferencePrice: bar.Bid, StopDistancePrice: 0.0050m, AdverseSlippagePrice: bar.AdverseSlippagePrice,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                ExpectedGrossPerUnitEur: 0.010m, ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: 0.005m, MarginPerUnitEur: 0.02m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m,
                ScoreLowerBound: 0.10d, ObservedMarketPrice: bar.ObservedMarketPrice);
        });

        CleanSlateReplayBar MakeReplayBar(long ts, decimal bid, decimal ask, decimal highBid, decimal lowBid, decimal openBid) =>
            new(
                TimestampUtcMs: ts, Symbol: "EURUSD", AssetClass: "FX_MAJOR", Factor: "FX_USD", Family: "MH-TSR",
                Bid: bid, Ask: ask, High: highBid, Low: lowBid, EurPerUnitPerPrice: 0.90m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m, MarginPerUnitEur: 0.02m,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m, AdverseSlippagePrice: 0.0001m,
                GapFractionQ99: 0.005m, CanCrossClose: false, CostBps: 2.0d, ObservedMarketPrice: (bid + ask) / 2m,
                Open: openBid);

        shortSession.StepTimestamp(t0, new[] { MakeReplayBar(t0, 1.1000m, 1.1002m, 1.1005m, 1.0995m, 1.1000m) });
        // Bar 1: Bid High = 1.1045 (< 1.1050), Spread = 0.0010 -> Ask High = 1.1055 >= 1.1050 -> MUST STOP OUT!
        shortSession.StepTimestamp(t0 + HourMs, new[] { MakeReplayBar(t0 + HourMs, 1.1010m, 1.1020m, 1.1045m, 1.1005m, 1.1010m) });
        var shortRes = shortSession.BuildResult();
        check(shortRes.ClosedCycles.Count == 1 && shortRes.ClosedCycles[0].ExitReason == "STOP_LOSS",
            $"W5-SEM-M3: Short stop triggers on Ask (HighBid=1.1045 + spread=0.0010 >= 1.1050; count={shortRes.ClosedCycles.Count}, reason={(shortRes.ClosedCycles.Count > 0 ? shortRes.ClosedCycles[0].ExitReason : "NONE")})");
        check(shortRes.ClosedCycles[0].ExitPrice >= 1.1050m,
            $"W5-SEM-M3: Short stop fill price >= StopPrice + slippage ({shortRes.ClosedCycles[0].ExitPrice})");

        // Case B: Short position does NOT trigger when AskHigh = 1.1049 < 1.1050.
        stepCount = 0;
        var shortNoHit = new CleanSlateCoreSession(cfg, candidateOverride: (bar, _) =>
        {
            if (stepCount++ > 0) return null;
            return new CleanSlateCandidate(
                Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: -1,
                ReferencePrice: bar.Bid, StopDistancePrice: 0.0050m, AdverseSlippagePrice: bar.AdverseSlippagePrice,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                ExpectedGrossPerUnitEur: 0.010m, ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: 0.005m, MarginPerUnitEur: 0.02m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m,
                ScoreLowerBound: 0.10d, ObservedMarketPrice: bar.ObservedMarketPrice);
        });
        shortNoHit.StepTimestamp(t0, new[] { MakeReplayBar(t0, 1.1000m, 1.1002m, 1.1005m, 1.0995m, 1.1000m) });
        shortNoHit.StepTimestamp(t0 + HourMs, new[] { MakeReplayBar(t0 + HourMs, 1.1010m, 1.1012m, 1.1047m, 1.1005m, 1.1010m) }); // AskHigh = 1.1049 < 1.1050
        check(shortNoHit.OpenPositionCount == 1, "W5-SEM-M3: Short stays open when AskHigh=1.1049 < StopPrice=1.1050");

        // Case C: Long position opened at Ask = 1.1002 with StopDistance = 0.0050 -> StopPrice = 1.0952.
        // Next bar has Bid Low = 1.0950 <= 1.0952 -> triggers STOP_LOSS on Bid!
        stepCount = 0;
        var longSession = new CleanSlateCoreSession(cfg, candidateOverride: (bar, _) =>
        {
            if (stepCount++ > 0) return null;
            return new CleanSlateCandidate(
                Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: 1,
                ReferencePrice: bar.Ask, StopDistancePrice: 0.0050m, AdverseSlippagePrice: bar.AdverseSlippagePrice,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                ExpectedGrossPerUnitEur: 0.010m, ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: 0.005m, MarginPerUnitEur: 0.02m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m,
                ScoreLowerBound: 0.10d, ObservedMarketPrice: bar.ObservedMarketPrice);
        });
        longSession.StepTimestamp(t0, new[] { MakeReplayBar(t0, 1.1000m, 1.1002m, 1.1005m, 1.0995m, 1.1000m) });
        longSession.StepTimestamp(t0 + HourMs, new[] { MakeReplayBar(t0 + HourMs, 1.0980m, 1.0990m, 1.1000m, 1.0950m, 1.0990m) });
        var longRes = longSession.BuildResult();
        check(longRes.ClosedCycles.Count == 1 && longRes.ClosedCycles[0].ExitReason == "STOP_LOSS" && longRes.ClosedCycles[0].ExitPrice <= 1.0952m,
            $"W5-SEM-M3: Long stop triggers on BidLow=1.0950 <= 1.0952 (reason={(longRes.ClosedCycles.Count > 0 ? longRes.ClosedCycles[0].ExitReason : "NONE")})");
    }

    private static void TestSemM3ReplayCausalSwapParity(Action<bool, string> check)
    {
        var mon21 = new DateTimeOffset(2025, 1, 6, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var wed21 = new DateTimeOffset(2025, 1, 8, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        check(CleanSlateCoreSession.CountRolloverSwapDays(mon21, mon21 + 4 * HourMs) ==
              CausalFinancingCostEstimator.CountRolloverSwapDays(mon21, mon21 + 4 * HourMs) &&
              CleanSlateCoreSession.CountRolloverSwapDays(wed21, wed21 + 4 * HourMs) == 3,
            "W5-SEM-M3: Replay CountRolloverSwapDays matches Core CausalFinancingCostEstimator (1x Mon, 3x Wed)");

        CleanSlateReplayDecisionRecord RunReplayAt(long ts)
        {
            var cfg = CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 500m, "W5_SWAP");
            var session = new CleanSlateCoreSession(cfg, candidateOverride: (bar, _) => new CleanSlateCandidate(
                Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: 1,
                ReferencePrice: bar.Ask, StopDistancePrice: 0.0050m, AdverseSlippagePrice: 0.0001m,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                ExpectedGrossPerUnitEur: 0.0020m, ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: 0.004m, MarginPerUnitEur: 0.02m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m,
                ScoreLowerBound: 0.10d, ObservedMarketPrice: bar.ObservedMarketPrice));
            var bar = new CleanSlateReplayBar(
                TimestampUtcMs: ts, Symbol: "EURUSD", AssetClass: "FX_MAJOR", Factor: "FX_USD", Family: "MH-TSR",
                Bid: 1.1000m, Ask: 1.1002m, High: 1.1005m, Low: 1.0995m, EurPerUnitPerPrice: 0.90m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m, MarginPerUnitEur: 0.02m,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m, AdverseSlippagePrice: 0.0001m,
                GapFractionQ99: 0.005m, CanCrossClose: false, CostBps: 2.0d, ObservedMarketPrice: 1.1001m,
                SwapPerDayPerUnitEur: 0.0010m);
            session.StepTimestamp(ts, new[] { bar });
            return session.BuildResult().Decisions[0];
        }

        var dMon = RunReplayAt(mon21);
        var dWed = RunReplayAt(wed21);
        check(dMon.Admitted, $"W5-SEM-M3: Replay admits candidate on Monday 21:00 UTC (1x swap; reason={dMon.Reason})");
        check(!dWed.Admitted, $"W5-SEM-M3: Replay rejects same candidate on Wednesday 21:00 UTC (3x Wed swap parity with Core & Cloud; reason={dWed.Reason})");
    }

    private static void TestSemM4FillRevalidationCoreReplayCloud(Action<bool, string> check)
    {
        // 1. Direct Core CleanSlateFillRevalidator tests
        var baseReq = new CleanSlateFillRevalidationRequest(
            Symbol: "EURUSD", Factor: "FX_USD", Direction: 1, VolumeUnits: 1000m,
            DecisionEntryPrice: 1.1002m, StopPrice: 1.0952m, DecisionSpreadPrice: 0.0002m,
            CurrentBid: 1.1000m, CurrentAsk: 1.1002m, EurPerUnitPerPrice: 0.90m,
            AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.005m, CanCrossClose: false,
            EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
            MinimumCommissionEur: 0.05m, EstimatedSwapPerUnitEur: 0m,
            PnlConversionFeeRate: 0.007m, IsEurQuoted: false,
            ExpectedGrossPerUnitEur: 0.0050m,
            CurrentEquityEur: 300m, EffectivePeakEquityEur: 300m,
            CurrentUsedMarginEur: 0m, CurrentFreeMarginEur: 300m,
            RequiredMarginForOrderEur: 33m,
            HeldPendingWorstCaseEur: 0m, ExistingFactorWorstCaseEur: 0m);

        var ok = CleanSlateFillRevalidator.Validate(baseReq);
        check(ok.Passed && ok.Reason == CleanSlateFillRevalidator.ReasonPass && ok.ExecutableFillPrice == 1.1002m,
            $"W5-SEM-M4: Core fill revalidation passes within bounds (reason={ok.Reason})");

        var wideSpread = CleanSlateFillRevalidator.Validate(baseReq with { CurrentBid = 1.1000m, CurrentAsk = 1.1010m });
        check(!wideSpread.Passed && wideSpread.Reason == CleanSlateFillRevalidator.ReasonSpreadWidened,
            $"W5-SEM-M4: Spread widening (>2.5x) rejected fail-closed ({wideSpread.Reason})");

        var edgeKilled = CleanSlateFillRevalidator.Validate(baseReq with { ExpectedGrossPerUnitEur = 0.0004m, MinimumCommissionEur = 0.50m });
        check(!edgeKilled.Passed && edgeKilled.Reason == CleanSlateFillRevalidator.ReasonCostInvalidatesEdge,
            $"W5-SEM-M4: Updated cost invalidating net edge rejected ({edgeKilled.Reason})");

        var marginBreach = CleanSlateFillRevalidator.Validate(baseReq with { RequiredMarginForOrderEur = 160m });
        check(!marginBreach.Passed && marginBreach.Reason == CleanSlateFillRevalidator.ReasonMarginExceeded,
            $"W5-SEM-M4: Updated margin exceeding 50% cap rejected ({marginBreach.Reason})");

        var ddBreach = CleanSlateFillRevalidator.Validate(baseReq with { HeldPendingWorstCaseEur = 82m });
        check(!ddBreach.Passed && ddBreach.Reason == CleanSlateFillRevalidator.ReasonRiskOrDdBreach,
            $"W5-SEM-M4: Held+Pending+New breaching continuous DD < 30% floor rejected ({ddBreach.Reason})");

        var factorShare = CleanSlateFillRevalidator.Validate(baseReq with { ExistingFactorWorstCaseEur = 32m });
        check(factorShare.Passed && factorShare.Reason == CleanSlateFillRevalidator.ReasonPass,
            $"W5-SEM-M4 (Val 1C): a shared-factor WCL above the retired 40% room cap is no longer a fill-time rejection; the hard floor still binds (ddBreach) ({factorShare.Reason})");

        var stopCrossed = CleanSlateFillRevalidator.Validate(baseReq with { CurrentBid = 1.0940m, CurrentAsk = 1.0942m });
        check(!stopCrossed.Passed && stopCrossed.Reason == CleanSlateFillRevalidator.ReasonStopCrossed,
            $"W5-SEM-M4: Executable fill price crossing stop rejected ({stopCrossed.Reason})");

        // 2. Replay path with FillTimeQuoteProvider (widened spread between decision & fill -> rejected!)
        var t0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var replayCfg = CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 500m, "W5_REVAL") with
        {
            FillTimeQuoteProvider = (decisionBar, _, _) => decisionBar with { Bid = 1.1000m, Ask = 1.1012m } // 6x spread widening!
        };
        var replaySession = new CleanSlateCoreSession(replayCfg, candidateOverride: (bar, _) => new CleanSlateCandidate(
            Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: 1,
            ReferencePrice: bar.Ask, StopDistancePrice: 0.0050m, AdverseSlippagePrice: 0.0001m,
            EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: 0.005m, CanCrossClose: false,
            EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
            ExpectedGrossPerUnitEur: 0.010m, ExpectedCostPerUnitEur: 0.0001m,
            SigmaCyclePerUnitEur: 0.004m, MarginPerUnitEur: 0.02m,
            MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m,
            ScoreLowerBound: 0.10d, ObservedMarketPrice: bar.ObservedMarketPrice));
        replaySession.StepTimestamp(t0, new[]
        {
            new CleanSlateReplayBar(t0, "EURUSD", "FX_MAJOR", "FX_USD", "MH-TSR",
                1.1000m, 1.1002m, 1.1005m, 1.0995m, 0.90m, 1000m, 1000m, 1000m, 0.02m,
                0.00003m, 0.00003m, 0.0001m, 0.005m, false, 2.0d, 1.1001m)
        });
        var replayRes = replaySession.BuildResult();
        check(replayRes.Decisions.Count == 1 && !replayRes.Decisions[0].Admitted &&
              replayRes.Decisions[0].Reason == CleanSlateFillRevalidator.ReasonSpreadWidened &&
              replaySession.OpenPositionCount == 0,
            $"W5-SEM-M4: Replay FillTimeQuoteProvider aborts fill on widened spread ({replayRes.Decisions[0].Reason})");

        // 3. Cloud adapter path with fillTimeQuoteProvider + DryRunExecutionGateway.SubmitEntry FillRevalidation
        var adp = new CleanSlateCloudStatelessAdapter(
            CleanSlateCloudConfig.CreateLiveOperational());
        var ldg = MakeFreshLedger(t0, 500m);
        adp.ReconstructFromBrokerLedger(ldg);
        var bCloud = MakeCloudBar(t0, "EURUSD", 1.1000m, 1.1002m, minVol: 1000m, stepVol: 1000m, maxVol: 1000m);
        var cloudEval = adp.EvaluateClosedBarTimestamp(
            t0, new[] { bCloud }, ldg,
            candidateOverride: (bar, _) => new CleanSlateCandidate(
                Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: 1,
                ReferencePrice: bar.Ask, StopDistancePrice: 0.0050m, AdverseSlippagePrice: 0.0001m,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                ExpectedGrossPerUnitEur: 0.010m, ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: 0.004m, MarginPerUnitEur: 0.02m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m,
                ScoreLowerBound: 0.10d, ObservedMarketPrice: bar.ObservedMarketPrice),
            fillTimeQuoteProvider: _ => bCloud with { Bid = 1.1000m, Ask = 1.1012m });
        check(cloudEval.Decisions.Count == 1 && !cloudEval.Decisions[0].Admitted &&
              cloudEval.Decisions[0].Reason == CleanSlateFillRevalidator.ReasonSpreadWidened &&
              cloudEval.AdvisoryOrderIntents.Count == 0,
            $"W5-SEM-M4: Cloud adapter fillTimeQuoteProvider aborts fill on widened spread ({cloudEval.Decisions[0].Reason})");

        var gw = new DryRunExecutionGateway();
        var lbl = CleanSlateOrderLabel.Format(4, "EURUSD", 1, t0);
        var entryReq = new CloudEntryExecutionRequest(t0, "EURUSD", 1, 1000m, 1.1002m, 1.0952m, 4, lbl, "ADMITTED");
        var ctxFail = new CloudExecutionPreFlightContext(
            IsTradingEnabled: true, MarketHoursIsOpened: true,
            MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 100000m,
            MinStopLossDistancePrice: 0.0010m,
            ExistingOpenPositionLabels: Array.Empty<string>(),
            ExistingPendingOrderLabels: Array.Empty<string>(),
            ExistingHistoryLabels: Array.Empty<string>(),
            OpenPositionIds: Array.Empty<string>(),
            FillRevalidation: baseReq with { CurrentBid = 1.1000m, CurrentAsk = 1.1010m });
        var recFail = gw.SubmitEntry(entryReq, ctxFail);
        check(!recFail.PreFlightPassed && !recFail.OrderTransmitted && recFail.Reason == CleanSlateFillRevalidator.ReasonSpreadWidened,
            $"W5-SEM-M4: DryRunExecutionGateway rejects entry when FillRevalidation fails ({recFail.Reason})");

        var recPass = gw.SubmitEntry(entryReq, ctxFail with { FillRevalidation = baseReq });
        check(recPass.PreFlightPassed && !recPass.OrderTransmitted,
            $"W5-SEM-M4: DryRunExecutionGateway passes pre-flight when FillRevalidation passes (orders=0; reason={recPass.Reason})");
    }

    private static void TestP1PnlConversionFeeRateEligibility(Action<bool, string> check)
    {
        var asOf = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var acct = new DynamicUniverseAccountState(
            EquityEur: 1000m, PeakEquityEur: 1000m, UsedMarginEur: 0m, FreeMarginEur: 1000m, AsOfUtcMs: asOf);
        var tiers = new[] { new DynamicLeverageTierSpec(1_000_000m, 20m) };
        var zeroSwap = new CausalFinancingProfile(0d, 0d);

        // Two identical marginal specs: Spread ~ 1.0 bps, Commission = 0 bps, Slippage = 8.5 bps -> base cost = 9.5 bps.
        // ExpectedGrossEdgeBps = 10.0 bps -> base net edge = +0.5 bps.
        // With PnlConversionFeeRate = 0.10m (10% of PnL):
        //   * Non-EUR symbol (EURUSD, USD-quoted) incurs 0.10 * 10.0 = +1.0 bps -> TotalCostBps = 10.5 bps -> Net = -0.5 bps -> REJECTED!
        //   * EUR-quoted symbol (GER40, EUR-quoted) incurs 0.0 bps -> TotalCostBps = 9.5 bps -> Net = +0.5 bps -> ELIGIBLE!
        var nonEur = new DynamicUniverseSymbolSpec(
            Symbol: "EURUSD", AssetClass: PepperstoneAssetClass.FxMajor, Factor: "FX_USD",
            Bid: 1.0000m, Ask: 1.0001m, EurPerUnitPerPrice: 1.0m,
            MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 100000m,
            CommissionPerSidePerUnitEur: 0m, MinimumCommissionPerSideEur: 0m,
            PnlConversionFeeRate: 0.10m, AccountPreciseLeverage: 20m, DynamicLeverageTiers: tiers,
            FinancingProfile: zeroSwap, UsesCanonicalDailySwapSchedule: true, CanCrossClose: true,
            MarketIsOpened: true, ValidHistoryBars: 200, LastQuoteTimestampUtcMs: asOf,
            StopDistanceFraction: 0.01d, AdverseSlippageBps: 8.5d, GapFractionQ99: 0.005m,
            ExpectedGrossEdgeBps: 10.0d, QuoteAsset: "USD");

        var eurQuoted = nonEur with
        {
            Symbol = "GER40",
            AssetClass = PepperstoneAssetClass.IndexCfd,
            Factor = "EQUITY_INDEX",
            QuoteAsset = "EUR"
        };

        var res = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { nonEur, eurQuoted });
        var aNonEur = res.AllAssessments.FirstOrDefault(a => a.Symbol == "EURUSD");
        var aEur = res.AllAssessments.FirstOrDefault(a => a.Symbol == "GER40");

        check(aNonEur is not null && !aNonEur.Eligible && aNonEur.RejectionReason == "REJECT_NON_POSITIVE_NET_EDGE",
            $"W5-P1: Non-EUR symbol tipped ineligible by PnlConversionFeeRate (reason={aNonEur?.RejectionReason}, totalCost={aNonEur?.TotalCostBps:F3})");
        check(aEur is not null && aEur.Eligible && Math.Abs(aEur.PnlConversionCostBps) < 1e-9d,
            $"W5-P1: EUR-quoted symbol has 0 PnL conversion fee and remains eligible (eligible={aEur?.Eligible}, convBps={aEur?.PnlConversionCostBps:F3})");
        check(aNonEur is not null && aEur is not null && aNonEur.TotalCostBps > aEur.TotalCostBps + 0.99d,
            $"W5-P1: Non-EUR TotalCostBps ({aNonEur?.TotalCostBps:F3}) exceeds EUR-quoted ({aEur?.TotalCostBps:F3}) by ~1.0 bps");
    }

    private static void TestR2AuditWitnesses(Action<bool, string> check)
    {
        // W9 (R1-M1): Stop crossed on TRIGGER side (Bid for Long, Ask for Short) inside spread MUST fail closed.
        var w9Base = new CleanSlateFillRevalidationRequest(
            Symbol: "EURUSD", Factor: "FX_USD", Direction: 1, VolumeUnits: 1000m,
            DecisionEntryPrice: 1.1000m, StopPrice: 1.0999m, DecisionSpreadPrice: 0.0002m,
            CurrentBid: 1.0998m, CurrentAsk: 1.1000m, EurPerUnitPerPrice: 0.90m,
            AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.005m, CanCrossClose: false,
            EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
            MinimumCommissionEur: 0.01m, EstimatedSwapPerUnitEur: 0m,
            PnlConversionFeeRate: 0.005m, IsEurQuoted: false,
            ExpectedGrossPerUnitEur: 0.0050m,
            CurrentEquityEur: 1000m, EffectivePeakEquityEur: 1000m,
            CurrentUsedMarginEur: 0m, CurrentFreeMarginEur: 1000m,
            RequiredMarginForOrderEur: 33m,
            HeldPendingWorstCaseEur: 0m, ExistingFactorWorstCaseEur: 0m);
        var w9Long = CleanSlateFillRevalidator.Validate(w9Base);
        check(!w9Long.Passed && w9Long.Reason == CleanSlateFillRevalidator.ReasonStopCrossed,
            $"W9-R1-M1: Long stop crossed on Bid (Bid=1.0998 <= Stop=1.0999 < Ask=1.1000) fails closed ({w9Long.Reason})");

        var w9Short = CleanSlateFillRevalidator.Validate(w9Base with
        {
            Direction = -1, DecisionEntryPrice = 1.1000m, CurrentBid = 1.1000m, CurrentAsk = 1.1002m, StopPrice = 1.1001m
        });
        check(!w9Short.Passed && w9Short.Reason == CleanSlateFillRevalidator.ReasonStopCrossed,
            $"W9-R1-M1: Short stop crossed on Ask (Bid=1.1000 < Stop=1.1001 <= Ask=1.1002) fails closed ({w9Short.Reason})");

        // W10 (R1-M2): EnforcePositiveNetEdge == true MUST fail closed when ExpectedGrossPerUnitEur <= 0m.
        var w10Base = w9Base with { StopPrice = 1.0950m };
        var w10Zero = CleanSlateFillRevalidator.Validate(w10Base with { ExpectedGrossPerUnitEur = 0m, EnforcePositiveNetEdge = true });
        var w10Neg = CleanSlateFillRevalidator.Validate(w10Base with { ExpectedGrossPerUnitEur = -0.01m, EnforcePositiveNetEdge = true });
        check(!w10Zero.Passed && w10Zero.Reason == CleanSlateFillRevalidator.ReasonCostInvalidatesEdge,
            $"W10-R1-M2: Gross=0m with EnforcePositiveNetEdge=true fails closed ({w10Zero.Reason})");
        check(!w10Neg.Passed && w10Neg.Reason == CleanSlateFillRevalidator.ReasonCostInvalidatesEdge,
            $"W10-R1-M2: Gross=-0.01m with EnforcePositiveNetEdge=true fails closed ({w10Neg.Reason})");

        // W11 (R1-M3): DryRunExecutionGateway MUST reject fail-closed when FillRevalidation == null.
        var t0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var gw = new DryRunExecutionGateway();
        var lbl = CleanSlateOrderLabel.Format(4, "EURUSD", 1, t0);
        var entryReq = new CloudEntryExecutionRequest(t0, "EURUSD", 1, 1000m, 1.1000m, 1.0950m, 4, lbl, "ADMITTED");
        var nullRevalCtx = new CloudExecutionPreFlightContext(
            IsTradingEnabled: true, MarketHoursIsOpened: true,
            MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 100000m,
            MinStopLossDistancePrice: 0.0010m,
            ExistingOpenPositionLabels: Array.Empty<string>(),
            ExistingPendingOrderLabels: Array.Empty<string>(),
            ExistingHistoryLabels: Array.Empty<string>(),
            OpenPositionIds: Array.Empty<string>(),
            FillRevalidation: null);
        var w11Null = gw.SubmitEntry(entryReq, nullRevalCtx);
        check(!w11Null.PreFlightPassed && !w11Null.OrderTransmitted && w11Null.Reason == "PREFLIGHT_MISSING_FILL_REVALIDATION",
            $"W11-R1-M3: DryRunExecutionGateway rejects FillRevalidation=null fail-closed ({w11Null.Reason})");

        // W12 (R1-M4): Replay records updated fillBar costs (MinimumCommissionEur = 0.50m -> RT 1.00 EUR, NOT stale 0.10 EUR).
        var cfgW12 = CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 500m, "W12_FILLBAR") with
        {
            FillTimeQuoteProvider = (decisionBar, _, _) => decisionBar with
            {
                Bid = 1.1001m,
                Ask = 1.1003m,
                MinimumCommissionEur = 0.50m
            }
        };
        int stepW12 = 0;
        var sessW12 = new CleanSlateCoreSession(cfgW12, candidateOverride: (bar, _) =>
        {
            if (stepW12++ > 0) return null;
            return new CleanSlateCandidate(
                Symbol: bar.Symbol, Factor: bar.Factor, Family: bar.Family, Direction: 1,
                ReferencePrice: bar.Ask, StopDistancePrice: 0.0050m, AdverseSlippagePrice: bar.AdverseSlippagePrice,
                EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                ExpectedGrossPerUnitEur: 0.010m, ExpectedCostPerUnitEur: 0.0001m,
                SigmaCyclePerUnitEur: 0.004m, MarginPerUnitEur: 0.02m,
                MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1000m,
                ScoreLowerBound: 0.10d, ObservedMarketPrice: bar.ObservedMarketPrice);
        });
        for (var k = 0; k < 5; k++)
        {
            var ts = t0 + k * HourMs;
            sessW12.StepTimestamp(ts, new[]
            {
                new CleanSlateReplayBar(ts, "EURUSD", "FX_MAJOR", "FX_USD", "MH-TSR",
                    1.1000m, 1.1002m, 1.1005m, 1.0995m, 0.90m, 1000m, 1000m, 1000m, 0.02m,
                    0.00003m, 0.00003m, 0.0001m, 0.005m, false, 2.0d, 1.1001m, MinimumCommissionEur: 0.05m)
            });
        }
        var resW12 = sessW12.BuildResult();
        check(resW12.ClosedCycles.Count == 1 && resW12.ClosedCycles[0].EntryPrice == 1.1003m && resW12.ClosedCycles[0].TotalCostEur == 1.00m,
            $"W12-R1-M4: Replay position uses fillBar MinimumCommissionEur=0.50m (RT=1.00 EUR, Entry=1.1003; got Entry={resW12.ClosedCycles[0].EntryPrice}, Cost={resW12.ClosedCycles[0].TotalCostEur})");

        // R1-m1: 7/7 instrument (chargeWeekends=true) over 7 calendar days counts 7 swap days (never 9!).
        var weekStart = new DateTimeOffset(2025, 1, 6, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var weekEnd = weekStart + 7L * 24L * HourMs;
        var days5x7 = CausalFinancingCostEstimator.CountRolloverSwapDays(weekStart, weekEnd, 1320, DayOfWeek.Wednesday, chargeWeekends: false);
        var days7x7 = CausalFinancingCostEstimator.CountRolloverSwapDays(weekStart, weekEnd, 1320, DayOfWeek.Wednesday, chargeWeekends: true);
        check(days5x7 == 7 && days7x7 == 7,
            $"R1-m1: 7 calendar days yields 7 swap days for both 5/7 (3x Wed) and 7/7 crypto (1x daily), never 9 (5/7={days5x7}, 7/7={days7x7})");

        // R1-m2: Broker suffixes with '_' and '+' normalize cleanly.
        var cRaw = PepperstoneSymbolTaxonomy.Classify("EURUSD_RAW");
        var cI = PepperstoneSymbolTaxonomy.Classify("EURUSD_i");
        var cPlus = PepperstoneSymbolTaxonomy.Classify("XAUUSD+");
        var cIdx = PepperstoneSymbolTaxonomy.Classify("US500_m");
        check(cRaw.AssetClass == PepperstoneAssetClass.FxMajor && cRaw.Factor == "FX_USD" &&
              cI.AssetClass == PepperstoneAssetClass.FxMajor && cI.Factor == "FX_USD" &&
              cPlus.AssetClass == PepperstoneAssetClass.MetalCfd && cPlus.Factor == "METALS" &&
              cIdx.AssetClass == PepperstoneAssetClass.IndexCfd && cIdx.Factor == "EQUITY_INDEX",
            $"R1-m2: Broker suffixes '_', '+' classify accurately (EURUSD_RAW={cRaw.Factor}, EURUSD_i={cI.Factor}, XAUUSD+={cPlus.Factor}, US500_m={cIdx.Factor})");

        // R1-m3: PnlConversionFeeRate increases MinLotWclEur for non-EUR symbols, 0 effect for EUR-quoted symbols.
        var acct = new DynamicUniverseAccountState(1000m, 1000m, 0m, 1000m, t0);
        var tiers = new[] { new DynamicLeverageTierSpec(1_000_000m, 20m) };
        var zeroSwap = new CausalFinancingProfile(0d, 0d);
        var specNoFee = new DynamicUniverseSymbolSpec(
            "EURUSD", PepperstoneAssetClass.FxMajor, "FX_USD", 1.0000m, 1.0001m, 1.0m,
            1000m, 1000m, 100000m, 0m, 0m, 0m, 20m, tiers, zeroSwap,
            true, true, true, 200, t0, 0.01d, 2.0d, 0.005m, 25.0d, QuoteAsset: "USD");
        var specWithFee = specNoFee with { PnlConversionFeeRate = 0.005m };
        var rNoFee = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { specNoFee }).AllAssessments[0];
        var rWithFee = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { specWithFee }).AllAssessments[0];
        check(rWithFee.MinLotWclEur > rNoFee.MinLotWclEur,
            $"R1-m3: Non-EUR MinLotWclEur increases with PnlConversionFeeRate ({rWithFee.MinLotWclEur:F4} > {rNoFee.MinLotWclEur:F4})");

        var eurNoFee = specNoFee with { Symbol = "GER40", AssetClass = PepperstoneAssetClass.IndexCfd, Factor = "EQUITY_INDEX", QuoteAsset = "EUR" };
        var eurWithFee = eurNoFee with { PnlConversionFeeRate = 0.005m };
        var rEur0 = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { eurNoFee }).AllAssessments[0];
        var rEurFee = DynamicUniverseEligibilityEngine.Evaluate(acct, new[] { eurWithFee }).AllAssessments[0];
        check(rEurFee.MinLotWclEur == rEur0.MinLotWclEur,
            $"R1-m3: EUR-quoted MinLotWclEur unaffected by PnlConversionFeeRate ({rEurFee.MinLotWclEur:F4} == {rEur0.MinLotWclEur:F4})");
    }
}
