// MXM Wave 6 (SEM-M5): Executable Adversarial Regression Witnesses for Active
// DynamicUniverseEligibilityEngine Fail-Closed Gate, ShadowCounterfactualReplay, and
// CrossMarketIntelligenceEngine Wiring across Core, Replay, and Cloud.
// Synthetic / deterministic checks ONLY — ZERO economic qualification, ZERO LocalStorage, ZERO real orders.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

public static class W6ActiveDynamicUniverseChecks
{
    public static void Run(Action<bool, string> check)
    {
        TestW1DynamicCapitalSensitivityNoHardcoded300(check);
        TestW2ClosedMarketAndUnfavorableTermsFailClosed(check);
        TestW3ActiveShadowCounterfactualReplayTelemetry(check);
        TestW4ActiveCrossMarketIntelligenceTelemetry(check);
        TestW5CoreReplayCloudParity(check);
        TestR2AuditRegressionWitnesses(check);
    }

    private static CloudBrokerLedgerSnapshot MakeFreshLedger(long ts, decimal equityEur) =>
        new(
            AccountBinding: "pepperstone:W6-TEST",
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

    private static CleanSlateReplayBar MakeReplayBar(
        long ts,
        string symbol,
        decimal bid,
        decimal ask,
        decimal eurPerUnitPerPrice = 0.90m,
        decimal minVol = 1_000m,
        decimal stepVol = 1_000m,
        decimal maxVol = 100_000m,
        decimal marginPerUnitEur = 0.033m,
        decimal entryCostPerUnitEur = 0.00003m,
        decimal closeCostPerUnitEur = 0.00003m,
        decimal minCommEur = 0.01m,
        decimal pnlConvFeeRate = 0m,
        bool marketIsOpened = true,
        decimal slippage = 0.0001m,
        string? quoteAsset = null)
    {
        var tax = PepperstoneSymbolTaxonomy.Classify(symbol, quoteAsset);
        var mid = (bid + ask) / 2m;
        return new CleanSlateReplayBar(
            TimestampUtcMs: ts,
            Symbol: symbol,
            AssetClass: tax.AssetClassName,
            Factor: tax.Factor,
            Family: "CLEAN_SLATE",
            Bid: bid,
            Ask: ask,
            High: ask * 1.001m,
            Low: bid * 0.999m,
            EurPerUnitPerPrice: eurPerUnitPerPrice,
            MinVolumeUnits: minVol,
            VolumeStepUnits: stepVol,
            MaxVolumeUnits: maxVol,
            MarginPerUnitEur: marginPerUnitEur,
            EntryCostPerUnitEur: entryCostPerUnitEur,
            CloseCostPerUnitEur: closeCostPerUnitEur,
            AdverseSlippagePrice: slippage,
            GapFractionQ99: 0.01m,
            CanCrossClose: false,
            CostBps: 2.0d,
            ObservedMarketPrice: mid,
            Open: mid,
            MinimumCommissionEur: minCommEur,
            SwapPerDayPerUnitEur: 0m,
            PnlConversionFeeRate: pnlConvFeeRate,
            QuoteAsset: quoteAsset ?? tax.QuoteCurrency,
            MarketIsOpened: marketIsOpened);
    }

    private static CloudBarQuote MakeCloudBar(
        long ts,
        string symbol,
        decimal bid,
        decimal ask,
        decimal eurPerUnitPerPrice = 0.90m,
        decimal minVol = 1_000m,
        decimal stepVol = 1_000m,
        decimal maxVol = 100_000m,
        decimal marginPerUnitEur = 0.033m,
        decimal entryCostPerUnitEur = 0.00003m,
        decimal closeCostPerUnitEur = 0.00003m,
        decimal minCommEur = 0.01m,
        decimal pnlConvFeeRate = 0m,
        bool marketIsOpened = true,
        decimal slippage = 0.0001m,
        string? quoteAsset = null)
    {
        var tax = PepperstoneSymbolTaxonomy.Classify(symbol, quoteAsset);
        var mid = (bid + ask) / 2m;
        return new CloudBarQuote(
            TimestampUtcMs: ts,
            Symbol: symbol,
            AssetClass: tax.AssetClassName,
            Factor: tax.Factor,
            Family: "CLEAN_SLATE",
            Bid: bid,
            Ask: ask,
            High: ask * 1.001m,
            Low: bid * 0.999m,
            EurPerUnitPerPrice: eurPerUnitPerPrice,
            MarginPerUnitEur: marginPerUnitEur,
            EntryCostPerUnitEur: entryCostPerUnitEur,
            CloseCostPerUnitEur: closeCostPerUnitEur,
            AdverseSlippagePrice: slippage,
            GapFractionQ99: 0.01m,
            CanCrossClose: false,
            MinVolumeUnits: minVol,
            VolumeStepUnits: stepVol,
            MaxVolumeUnits: maxVol,
            CostBps: 2.0d,
            ObservedMarketPrice: mid,
            MinimumCommissionEur: minCommEur,
            SwapPerDayPerUnitEur: 0m,
            Open: mid,
            PnlConversionFeeRate: pnlConvFeeRate,
            QuoteAsset: quoteAsset ?? tax.QuoteCurrency,
            MarketIsOpened: marketIsOpened);
    }

    private static CleanSlateCandidate MakeCandidateFromReplay(CleanSlateReplayBar b, decimal stopDist, decimal expGrossPerUnit) =>
        new(
            Symbol: b.Symbol,
            Factor: b.Factor,
            Family: b.Family,
            Direction: 1,
            ReferencePrice: b.Ask,
            StopDistancePrice: stopDist,
            AdverseSlippagePrice: b.AdverseSlippagePrice,
            EurPerUnitPerPrice: b.EurPerUnitPerPrice,
            GapFractionQ99: b.GapFractionQ99,
            CanCrossClose: false,
            EntryCostPerUnitEur: b.EntryCostPerUnitEur,
            CloseCostPerUnitEur: b.CloseCostPerUnitEur,
            ExpectedGrossPerUnitEur: expGrossPerUnit,
            ExpectedCostPerUnitEur: b.EntryCostPerUnitEur + b.CloseCostPerUnitEur,
            SigmaCyclePerUnitEur: stopDist * 0.5m,
            MarginPerUnitEur: b.MarginPerUnitEur,
            MinVolumeUnits: b.MinVolumeUnits,
            VolumeStepUnits: b.VolumeStepUnits,
            MaxVolumeUnits: b.MaxVolumeUnits,
            ScoreLowerBound: 1.5d,
            ObservedMarketPrice: b.ObservedMarketPrice);

    private static CleanSlateCandidate MakeCandidateFromCloud(CloudBarQuote b, decimal stopDist, decimal expGrossPerUnit) =>
        new(
            Symbol: b.Symbol,
            Factor: b.Factor,
            Family: b.Family,
            Direction: 1,
            ReferencePrice: b.Ask,
            StopDistancePrice: stopDist,
            AdverseSlippagePrice: b.AdverseSlippagePrice,
            EurPerUnitPerPrice: b.EurPerUnitPerPrice,
            GapFractionQ99: b.GapFractionQ99,
            CanCrossClose: false,
            EntryCostPerUnitEur: b.EntryCostPerUnitEur,
            CloseCostPerUnitEur: b.CloseCostPerUnitEur,
            ExpectedGrossPerUnitEur: expGrossPerUnit,
            ExpectedCostPerUnitEur: b.EntryCostPerUnitEur + b.CloseCostPerUnitEur,
            SigmaCyclePerUnitEur: stopDist * 0.5m,
            MarginPerUnitEur: b.MarginPerUnitEur,
            MinVolumeUnits: b.MinVolumeUnits,
            VolumeStepUnits: b.VolumeStepUnits,
            MaxVolumeUnits: b.MaxVolumeUnits,
            ScoreLowerBound: 1.5d,
            ObservedMarketPrice: b.ObservedMarketPrice);

    private static void TestW1DynamicCapitalSensitivityNoHardcoded300(Action<bool, string> check)
    {
        // Heavy XAUUSD contract: MinVol=1, Mid=2000, EurPerUnitPerPrice=0.90 -> Notional=1800 EUR,
        // Stop=50 (2.5%) -> MinLotWcl ≈ 45.5 EUR, Margin=90 EUR.
        // Val 1C: the 6% per-position cap is retired; at 300 EUR the min-lot WCL (~45.5) fits the hard room (84) so the universe gate
        // admits it, and the single Core allocator refuses it fail-closed: frontier volume < 1 min lot (REJECT_GRANULARITY_FRONTIER).
        // (pre-Val 1C) At 300 EUR equity (6% cap = 18 EUR): REJECTED fail-closed by DynamicUniverseEligibilityEngine.
        // At 2,000 EUR equity (6% cap = 120 EUR): ADMITTED in BOTH Cloud and Replay!
        var t0 = new DateTimeOffset(2025, 2, 3, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        // --- Cloud at 300 EUR ---
        var cloud300 = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_CAP300", requireMatureSignal: false));
        var ledger300 = MakeFreshLedger(t0, 300m);
        cloud300.ReconstructFromBrokerLedger(ledger300);
        var heavyCloudBar = MakeCloudBar(t0, "XAUUSD", 2000.00m, 2000.20m, eurPerUnitPerPrice: 0.90m,
            minVol: 1m, stepVol: 1m, maxVol: 10m, marginPerUnitEur: 90m, entryCostPerUnitEur: 0.05m, closeCostPerUnitEur: 0.05m, minCommEur: 0.05m, slippage: 0.20m);
        var resC300 = cloud300.EvaluateClosedBarTimestamp(t0, new[] { heavyCloudBar }, ledger300,
            candidateOverride: (b, _) => MakeCandidateFromCloud(b, stopDist: 50m, expGrossPerUnit: 12m));
        check(resC300.Decisions.Count == 1 && !resC300.Decisions[0].Admitted &&
              resC300.Decisions[0].Reason == "REJECT_GRANULARITY_FRONTIER" &&
              resC300.AdvisoryOrderIntents.Count == 0,
            $"W6-W1: Cloud rejects heavy XAUUSD fail-closed at 300 EUR (reason={resC300.Decisions.FirstOrDefault()?.Reason})");

        // --- Cloud at 2,000 EUR ---
        var cloud2000 = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_CAP2000", requireMatureSignal: false));
        var ledger2000 = MakeFreshLedger(t0, 2_000m);
        cloud2000.ReconstructFromBrokerLedger(ledger2000);
        var resC2000 = cloud2000.EvaluateClosedBarTimestamp(t0, new[] { heavyCloudBar }, ledger2000,
            candidateOverride: (b, _) => MakeCandidateFromCloud(b, stopDist: 50m, expGrossPerUnit: 12m));
        check(resC2000.Decisions.Count == 1 && resC2000.Decisions[0].Admitted && resC2000.AdvisoryOrderIntents.Count == 1,
            $"W6-W1: Cloud admits heavy XAUUSD at 2,000 EUR dynamic capital (reason={resC2000.Decisions.FirstOrDefault()?.Reason})");

        // --- Replay at 300 EUR vs 2,000 EUR ---
        var heavyReplayBar = MakeReplayBar(t0, "XAUUSD", 2000.00m, 2000.20m, eurPerUnitPerPrice: 0.90m,
            minVol: 1m, stepVol: 1m, maxVol: 10m, marginPerUnitEur: 90m, entryCostPerUnitEur: 0.05m, closeCostPerUnitEur: 0.05m, minCommEur: 0.05m, slippage: 0.20m);
        var resR300 = CleanSlateReplayRunner.Run(
            CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 300m, "W6_R300"),
            new[] { heavyReplayBar },
            candidateOverride: (b, _) => MakeCandidateFromReplay(b, stopDist: 50m, expGrossPerUnit: 12m));
        var resR2000 = CleanSlateReplayRunner.Run(
            CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 2_000m, "W6_R2000"),
            new[] { heavyReplayBar },
            candidateOverride: (b, _) => MakeCandidateFromReplay(b, stopDist: 50m, expGrossPerUnit: 12m));

        check(resR300.Decisions.Count == 1 && !resR300.Decisions[0].Admitted &&
              resR300.Decisions[0].Reason == "REJECT_GRANULARITY_FRONTIER" &&
              resR300.OpenPositionsAtEnd == 0,
            $"W6-W1: Replay rejects heavy XAUUSD fail-closed at 300 EUR (reason={resR300.Decisions.FirstOrDefault()?.Reason})");
        check(resR2000.Decisions.Count == 1 && resR2000.Decisions[0].Admitted && resR2000.OpenPositionsAtEnd == 1,
            $"W6-W1: Replay admits heavy XAUUSD at 2,000 EUR dynamic capital (reason={resR2000.Decisions.FirstOrDefault()?.Reason})");
        check(resR300.DynamicUniverseTelemetry is { Enabled: true, CumulativeRejectedCount: 0, CumulativeEligibleCount: 1, LastEquityEur: 300m } &&
              resR300.DynamicUniverseTelemetry.RejectionReasonCounts.GetValueOrDefault("REJECT_UNFEASIBLE_MIN_LOT_RISK") == 0 &&
              resR2000.DynamicUniverseTelemetry is { Enabled: true, CumulativeEligibleCount: 1, LastEquityEur: 2_000m },
            "W6-W1: Replay DynamicUniverseTelemetry records exact dynamic equity and rejection reason counts");
    }

    private static void TestW2ClosedMarketAndUnfavorableTermsFailClosed(Action<bool, string> check)
    {
        var t0 = new DateTimeOffset(2025, 2, 3, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        // Case A: MarketIsOpened = false -> UNIVERSE_INELIGIBLE:REJECT_MARKET_CLOSED
        var closedCloud = MakeCloudBar(t0, "EURUSD", 1.1000m, 1.1001m, marketIsOpened: false);
        var closedReplay = MakeReplayBar(t0, "EURUSD", 1.1000m, 1.1001m, marketIsOpened: false);

        // Case B: Excessive MinimumCommissionPerSideEur (10 EUR on ~990 EUR notional -> ~202 bps > 35 bps cap)
        var highCommCloud = MakeCloudBar(t0, "GBPUSD", 1.2500m, 1.2501m, minCommEur: 10m);
        var highCommReplay = MakeReplayBar(t0, "GBPUSD", 1.2500m, 1.2501m, minCommEur: 10m);

        // Case C: High PnlConversionFeeRate (0.10 on non-EUR quoted USDJPY -> PnL conversion cost > 35 bps cap)
        var highConvCloud = MakeCloudBar(t0, "USDJPY", 150.00m, 150.02m, eurPerUnitPerPrice: 0.006m, pnlConvFeeRate: 0.10m, slippage: 0.01m);
        var highConvReplay = MakeReplayBar(t0, "USDJPY", 150.00m, 150.02m, eurPerUnitPerPrice: 0.006m, pnlConvFeeRate: 0.10m, slippage: 0.01m);

        var adp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_W2_CLOUD", requireMatureSignal: false));
        var ledger = MakeFreshLedger(t0, 1_000m);
        adp.ReconstructFromBrokerLedger(ledger);
        var cRes = adp.EvaluateClosedBarTimestamp(
            t0,
            new[] { closedCloud, highCommCloud, highConvCloud },
            ledger,
            candidateOverride: (b, _) => MakeCandidateFromCloud(
                b,
                stopDist: b.Symbol == "USDJPY" ? 0.30m : 0.0020m,
                expGrossPerUnit: b.Symbol == "USDJPY" ? 0.50m : 0.0050m));

        var rRes = CleanSlateReplayRunner.Run(
            CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 1_000m, "W6_W2_REPLAY"),
            new[] { closedReplay, highCommReplay, highConvReplay },
            candidateOverride: (b, _) => MakeCandidateFromReplay(
                b,
                stopDist: b.Symbol == "USDJPY" ? 0.30m : 0.0020m,
                expGrossPerUnit: b.Symbol == "USDJPY" ? 0.50m : 0.0050m));

        check(cRes.AdvisoryOrderIntents.Count == 0 && rRes.OpenPositionsAtEnd == 0,
            "W6-W2: Zero candidates admitted when market closed / high min-comm / high PnL conversion fee");

        var cEur = cRes.Decisions.First(d => d.Symbol == "EURUSD");
        var cGbp = cRes.Decisions.First(d => d.Symbol == "GBPUSD");
        var cJpy = cRes.Decisions.First(d => d.Symbol == "USDJPY");
        var rEur = rRes.Decisions.First(d => d.Symbol == "EURUSD");
        var rGbp = rRes.Decisions.First(d => d.Symbol == "GBPUSD");
        var rJpy = rRes.Decisions.First(d => d.Symbol == "USDJPY");

        check(!cEur.Admitted && cEur.Reason == "UNIVERSE_INELIGIBLE:REJECT_MARKET_CLOSED" && rEur.Reason == cEur.Reason,
            $"W6-W2: MarketIsOpened=false fails closed identically in Cloud & Replay (cloud={cEur.Reason}, replay={rEur.Reason})");
        check(!cGbp.Admitted && cGbp.Reason == "UNIVERSE_INELIGIBLE:REJECT_COST_EXCEEDS_CAP" && rGbp.Reason == cGbp.Reason,
            $"W6-W2: Excessive MinimumCommissionPerSideEur fails closed identically in Cloud & Replay (cloud={cGbp.Reason}, replay={rGbp.Reason})");
        check(!cJpy.Admitted && cJpy.Reason == "UNIVERSE_INELIGIBLE:REJECT_COST_EXCEEDS_CAP" && rJpy.Reason == cJpy.Reason,
            $"W6-W2: Excessive PnlConversionFeeRate on non-EUR symbol fails closed identically in Cloud & Replay (cloud={cJpy.Reason}, replay={rJpy.Reason})");
    }

    private static void TestW3ActiveShadowCounterfactualReplayTelemetry(Action<bool, string> check)
    {
        // Multi-bar run with 1 admitted symbol (EURUSD) and 1 universe-rejected symbol (GBPUSD, MarketIsOpened=false at bar 0).
        // Horizon = 4 bars. Prices trend up cleanly over bars 0..6 so matured shadow net bps are strictly positive and finite.
        var t0 = new DateTimeOffset(2025, 2, 3, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        const long stepMs = 3_600_000L;

        var replayBars = new List<CleanSlateReplayBar>();
        var cloudSteps = new List<(long Ts, IReadOnlyList<CloudBarQuote> Bars)>();
        for (var i = 0; i < 7; i++)
        {
            var ts = t0 + i * stepMs;
            var eurBid = 1.1000m + i * 0.0020m;
            var gbpBid = 1.2500m + i * 0.0025m;
            var gbpOpen = i != 0; // Closed at bar 0 -> rejected by DynamicUniverse, then open on subsequent bars for counterfactual resolution!

            replayBars.Add(MakeReplayBar(ts, "EURUSD", eurBid, eurBid + 0.0001m));
            replayBars.Add(MakeReplayBar(ts, "GBPUSD", gbpBid, gbpBid + 0.0001m, marketIsOpened: gbpOpen));

            cloudSteps.Add((ts, new[]
            {
                MakeCloudBar(ts, "EURUSD", eurBid, eurBid + 0.0001m),
                MakeCloudBar(ts, "GBPUSD", gbpBid, gbpBid + 0.0001m, marketIsOpened: gbpOpen),
            }));
        }

        // Replay + CLI summary
        var replayCfg = CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 500m, "W6_W3_SHADOW");
        var rRes = CleanSlateReplayRunner.Run(replayCfg, replayBars,
            candidateOverride: (b, _) => b.TimestampUtcMs == t0 ? MakeCandidateFromReplay(b, 0.0020m, 0.0030m) : null);

        var rSh = rRes.ShadowCounterfactualTelemetry;
        check(rSh is { Enabled: true, EnqueuedEpisodes: 2, EnqueuedAcceptedEpisodes: 1, EnqueuedRejectedEpisodes: 1, MaturedEpisodes: 2, WeightsFinite: true },
            $"W6-W3: Replay ShadowCounterfactualReplay enqueued 1 accepted + 1 rejected and matured both causally (got enq={rSh?.EnqueuedEpisodes}, acc={rSh?.EnqueuedAcceptedEpisodes}, rej={rSh?.EnqueuedRejectedEpisodes}, mat={rSh?.MaturedEpisodes})");
        check(rSh is not null &&
              rSh.EnqueuedByDecisionReason.GetValueOrDefault("ADMIT") == 1 &&
              rSh.EnqueuedByDecisionReason.GetValueOrDefault("UNIVERSE_INELIGIBLE:REJECT_MARKET_CLOSED") == 1 &&
              rSh.MeanAcceptedNetShadowBps > 0d &&
              rSh.MeanRejectedNetShadowBps > 0d &&
              double.IsFinite(rSh.MeanMaturedNetShadowBps),
            $"W6-W3: Replay ShadowCounterfactualTelemetry computes real accepted/rejected opportunity cost (accBps={rSh?.MeanAcceptedNetShadowBps:F2}, rejBps={rSh?.MeanRejectedNetShadowBps:F2})");

        // CLI receipt carries all 3 W6 telemetry summaries
        var cliSummary = CleanSlateReplayCli.Execute(new[] { "--synthetic-smoke", "--initial-equity", "500", "--mode", "LiveOperational" }, out _);
        check(cliSummary.DynamicUniverseTelemetry is { Enabled: true } &&
              cliSummary.ShadowCounterfactualTelemetry is { Enabled: true } &&
              cliSummary.CrossMarketTelemetry is { Enabled: true, ClosedTimestampCount: 48, ActiveSymbols: 1 },
            "W6-W3: CleanSlateReplayCliSummary receipt exposes DynamicUniverse, ShadowCounterfactual, and CrossMarket telemetry");

        // Cloud adapter diagnostic snapshot
        var adp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_W3_CLOUD", requireMatureSignal: false));
        var ledger = MakeFreshLedger(t0, 500m);
        adp.ReconstructFromBrokerLedger(ledger);
        for (var i = 0; i < cloudSteps.Count; i++)
        {
            var stepLedger = ledger with { CapturedAtUtcMs = cloudSteps[i].Ts };
            adp.EvaluateClosedBarTimestamp(
                cloudSteps[i].Ts,
                cloudSteps[i].Bars,
                stepLedger,
                candidateOverride: (b, _) => b.TimestampUtcMs == t0 ? MakeCandidateFromCloud(b, 0.0020m, 0.0030m) : null);
        }
        var diag = adp.BuildDiagnosticSnapshot();
        check(diag.ShadowCounterfactual is { Enabled: true, EnqueuedEpisodes: 2, EnqueuedAcceptedEpisodes: 1, EnqueuedRejectedEpisodes: 1, MaturedEpisodes: 2, WeightsFinite: true },
            $"W6-W3: Cloud diagnostic snapshot exposes matured ShadowCounterfactualReplay telemetry (enq={diag.ShadowCounterfactual.EnqueuedEpisodes}, mat={diag.ShadowCounterfactual.MaturedEpisodes})");
        check(diag.ShadowCounterfactual.MeanAcceptedNetShadowBps > 0d &&
              diag.ShadowCounterfactual.MeanRejectedNetShadowBps > 0d &&
              Math.Abs(diag.ShadowCounterfactual.MeanMaturedNetShadowBps - rSh!.MeanMaturedNetShadowBps) < 1e-9d,
            "W6-W3: Cloud and Replay ShadowCounterfactualReplay matured net bps match bit-for-bit");
    }

    private static void TestW4ActiveCrossMarketIntelligenceTelemetry(Action<bool, string> check)
    {
        var t0 = new DateTimeOffset(2025, 2, 3, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        const long stepMs = 3_600_000L;
        var replayBars = new List<CleanSlateReplayBar>();
        var cloudSteps = new List<(long Ts, IReadOnlyList<CloudBarQuote> Bars)>();

        for (var i = 0; i < 8; i++)
        {
            var ts = t0 + i * stepMs;
            var s = (i % 2 == 0 ? 1m : -0.4m);
            var eur = 1.1000m + i * 0.0010m + s * 0.0005m;
            var gbp = 1.2500m + i * 0.0012m - s * 0.0004m;
            var spx = 5_000.0m + i * 8.0m + s * 3.0m;
            var oil = 72.0m + i * 0.25m - s * 0.10m;

            replayBars.Add(MakeReplayBar(ts, "EURUSD", eur, eur + 0.0001m));
            replayBars.Add(MakeReplayBar(ts, "GBPUSD", gbp, gbp + 0.0001m));
            replayBars.Add(MakeReplayBar(ts, "US500", spx, spx + 0.50m, eurPerUnitPerPrice: 0.90m, minVol: 0.1m, stepVol: 0.1m, marginPerUnitEur: 220m, slippage: 0.25m));
            replayBars.Add(MakeReplayBar(ts, "SpotCrude", oil, oil + 0.03m, eurPerUnitPerPrice: 0.90m, minVol: 1m, stepVol: 1m, marginPerUnitEur: 6.5m, slippage: 0.02m));

            cloudSteps.Add((ts, new[]
            {
                MakeCloudBar(ts, "EURUSD", eur, eur + 0.0001m),
                MakeCloudBar(ts, "GBPUSD", gbp, gbp + 0.0001m),
                MakeCloudBar(ts, "US500", spx, spx + 0.50m, eurPerUnitPerPrice: 0.90m, minVol: 0.1m, stepVol: 0.1m, marginPerUnitEur: 220m, slippage: 0.25m),
                MakeCloudBar(ts, "SpotCrude", oil, oil + 0.03m, eurPerUnitPerPrice: 0.90m, minVol: 1m, stepVol: 1m, marginPerUnitEur: 6.5m, slippage: 0.02m),
            }));
        }

        var rRes = CleanSlateReplayRunner.Run(
            CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 1_000m, "W6_W4_CM"),
            replayBars);

        var adp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_W4_CLOUD", requireMatureSignal: false));
        var ledger = MakeFreshLedger(t0, 1_000m);
        adp.ReconstructFromBrokerLedger(ledger);
        for (var i = 0; i < cloudSteps.Count; i++)
        {
            adp.EvaluateClosedBarTimestamp(cloudSteps[i].Ts, cloudSteps[i].Bars, ledger with { CapturedAtUtcMs = cloudSteps[i].Ts });
        }
        var diag = adp.BuildDiagnosticSnapshot();
        var lastTs = t0 + 7 * stepMs;

        check(rRes.CrossMarketTelemetry is { Enabled: true, ClosedTimestampCount: 8, ActiveSymbols: 4 } &&
              rRes.CrossMarketTelemetry.LatestTimestampUtcMs == lastTs &&
              rRes.CrossMarketTelemetry.GlobalVolatility > 0d &&
              double.IsFinite(rRes.CrossMarketTelemetry.FactorUsd) &&
              double.IsFinite(rRes.CrossMarketTelemetry.FactorRisk) &&
              double.IsFinite(rRes.CrossMarketTelemetry.FactorEnergy),
            "W6-W4: Replay CrossMarketIntelligenceEngine telemetry populated causally with 4 active symbols");

        check(diag.CrossMarket is { Enabled: true, ClosedTimestampCount: 8, ActiveSymbols: 4 } &&
              diag.CrossMarket.LatestTimestampUtcMs == lastTs &&
              Math.Abs(diag.CrossMarket.GlobalVolatility - rRes.CrossMarketTelemetry!.GlobalVolatility) < 1e-12d &&
              Math.Abs(diag.CrossMarket.FactorUsd - rRes.CrossMarketTelemetry.FactorUsd) < 1e-12d &&
              Math.Abs(diag.CrossMarket.FactorRisk - rRes.CrossMarketTelemetry.FactorRisk) < 1e-12d &&
              Math.Abs(diag.CrossMarket.FactorEnergy - rRes.CrossMarketTelemetry.FactorEnergy) < 1e-12d,
            "W6-W4: Cloud diagnostic snapshot CrossMarket telemetry matches Replay bit-for-bit");
    }

    private static void TestW5CoreReplayCloudParity(Action<bool, string> check)
    {
        var t0 = new DateTimeOffset(2025, 2, 3, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var equity = 600m;

        // 3 symbols: EURUSD (eligible), XAUUSD heavy (rejected min-lot risk at 600 EUR: WCL≈45.5 > 36 EUR), GBPUSD (market closed).
        var rEur = MakeReplayBar(t0, "EURUSD", 1.1000m, 1.1001m);
        var rXau = MakeReplayBar(t0, "XAUUSD", 2000.00m, 2000.20m, eurPerUnitPerPrice: 0.90m, minVol: 1m, stepVol: 1m, maxVol: 10m, marginPerUnitEur: 90m, entryCostPerUnitEur: 0.05m, closeCostPerUnitEur: 0.05m, minCommEur: 0.05m, slippage: 0.20m);
        var rGbp = MakeReplayBar(t0, "GBPUSD", 1.2500m, 1.2501m, marketIsOpened: false);

        var cEur = MakeCloudBar(t0, "EURUSD", 1.1000m, 1.1001m);
        var cXau = MakeCloudBar(t0, "XAUUSD", 2000.00m, 2000.20m, eurPerUnitPerPrice: 0.90m, minVol: 1m, stepVol: 1m, maxVol: 10m, marginPerUnitEur: 90m, entryCostPerUnitEur: 0.05m, closeCostPerUnitEur: 0.05m, minCommEur: 0.05m, slippage: 0.20m);
        var cGbp = MakeCloudBar(t0, "GBPUSD", 1.2500m, 1.2501m, marketIsOpened: false);

        // Direct Core DynamicUniverseEligibilityEngine evaluation
        var runtimeCfg = CleanSlateDynamicUniverseGate.CreateRuntimeDefaultConfig();
        var coreSpecs = new[]
        {
            CleanSlateDynamicUniverseGate.BuildSymbolSpec(rEur.Symbol, rEur.Factor, rEur.Bid, rEur.Ask, rEur.EurPerUnitPerPrice, rEur.MinVolumeUnits, rEur.VolumeStepUnits, rEur.MaxVolumeUnits, rEur.MarginPerUnitEur, rEur.EntryCostPerUnitEur, rEur.CloseCostPerUnitEur, rEur.MinimumCommissionEur, rEur.PnlConversionFeeRate, rEur.AccountPreciseLeverage, rEur.DynamicLeverageTiers, rEur.SwapPerDayPerUnitEur, rEur.RolloverUtcMinute, rEur.TripleSwapWeekday, rEur.ChargeSwapAtWeekends, rEur.CanCrossClose, rEur.MarketIsOpened, 1, t0, rEur.AdverseSlippagePrice, rEur.GapFractionQ99, rEur.QuoteAsset, MakeCandidateFromReplay(rEur, 0.0020m, 0.0030m), null, 4, 0m),
            CleanSlateDynamicUniverseGate.BuildSymbolSpec(rXau.Symbol, rXau.Factor, rXau.Bid, rXau.Ask, rXau.EurPerUnitPerPrice, rXau.MinVolumeUnits, rXau.VolumeStepUnits, rXau.MaxVolumeUnits, rXau.MarginPerUnitEur, rXau.EntryCostPerUnitEur, rXau.CloseCostPerUnitEur, rXau.MinimumCommissionEur, rXau.PnlConversionFeeRate, rXau.AccountPreciseLeverage, rXau.DynamicLeverageTiers, rXau.SwapPerDayPerUnitEur, rXau.RolloverUtcMinute, rXau.TripleSwapWeekday, rXau.ChargeSwapAtWeekends, rXau.CanCrossClose, rXau.MarketIsOpened, 1, t0, rXau.AdverseSlippagePrice, rXau.GapFractionQ99, rXau.QuoteAsset, MakeCandidateFromReplay(rXau, 50m, 12m), null, 4, 0m),
            CleanSlateDynamicUniverseGate.BuildSymbolSpec(rGbp.Symbol, rGbp.Factor, rGbp.Bid, rGbp.Ask, rGbp.EurPerUnitPerPrice, rGbp.MinVolumeUnits, rGbp.VolumeStepUnits, rGbp.MaxVolumeUnits, rGbp.MarginPerUnitEur, rGbp.EntryCostPerUnitEur, rGbp.CloseCostPerUnitEur, rGbp.MinimumCommissionEur, rGbp.PnlConversionFeeRate, rGbp.AccountPreciseLeverage, rGbp.DynamicLeverageTiers, rGbp.SwapPerDayPerUnitEur, rGbp.RolloverUtcMinute, rGbp.TripleSwapWeekday, rGbp.ChargeSwapAtWeekends, rGbp.CanCrossClose, rGbp.MarketIsOpened, 1, t0, rGbp.AdverseSlippagePrice, rGbp.GapFractionQ99, rGbp.QuoteAsset, MakeCandidateFromReplay(rGbp, 0.0020m, 0.0030m), null, 4, 0m),
        };
        var coreRes = DynamicUniverseEligibilityEngine.Evaluate(
            new DynamicUniverseAccountState(equity, equity, 0m, equity, t0),
            coreSpecs,
            runtimeCfg);

        // Replay
        var replayRes = CleanSlateReplayRunner.Run(
            CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, equity, "W6_W5_REPLAY"),
            new[] { rEur, rXau, rGbp },
            candidateOverride: (b, _) => MakeCandidateFromReplay(b, b.Symbol == "XAUUSD" ? 50m : 0.0020m, b.Symbol == "XAUUSD" ? 12m : 0.0030m));

        // Cloud
        var adp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_W5_CLOUD", requireMatureSignal: false));
        var ledger = MakeFreshLedger(t0, equity);
        adp.ReconstructFromBrokerLedger(ledger);
        var cloudRes = adp.EvaluateClosedBarTimestamp(
            t0,
            new[] { cEur, cXau, cGbp },
            ledger,
            candidateOverride: (b, _) => MakeCandidateFromCloud(b, b.Symbol == "XAUUSD" ? 50m : 0.0020m, b.Symbol == "XAUUSD" ? 12m : 0.0030m));

        foreach (var sym in new[] { "EURUSD", "GBPUSD", "XAUUSD" })
        {
            var coreA = coreRes.AllAssessments.First(a => a.Symbol == sym);
            var repD = replayRes.Decisions.First(d => d.Symbol == sym);
            var cldD = cloudRes.Decisions.First(d => d.Symbol == sym);

            // Val 1C: universe eligibility (Core DUEE) and the final allocator admission are distinct layers: XAUUSD is now eligible
            // (per-position cap retired) and refused by the single Core allocator, identically in Replay and Cloud.
            var prefix = CleanSlateDynamicUniverseGate.RejectionReasonPrefix;
            check(repD.Admitted == cldD.Admitted && repD.Reason == cldD.Reason &&
                  (coreA.Eligible ? !repD.Reason.StartsWith(prefix, StringComparison.Ordinal) : !repD.Admitted),
                $"W6-W5: Core == Replay == Cloud eligibility parity for {sym} (core={coreA.Eligible}, replay={repD.Admitted}:{repD.Reason}, cloud={cldD.Admitted}:{cldD.Reason})");
            if (!coreA.Eligible)
            {
                var expectedReason = CleanSlateDynamicUniverseGate.RejectionReasonPrefix + coreA.RejectionReason;
                check(repD.Reason == expectedReason && cldD.Reason == expectedReason,
                    $"W6-W5: Core == Replay == Cloud exact rejection reason parity for {sym} ({expectedReason})");
            }
        }

        var rDu = replayRes.DynamicUniverseTelemetry!;
        var cDu = cloudRes.DynamicUniverseTelemetry!;
        check(rDu.CumulativeEligibleCount == 2 && cDu.CumulativeEligibleCount == 2 &&
              rDu.CumulativeRejectedCount == 1 && cDu.CumulativeRejectedCount == 1 &&
              rDu.RejectionReasonCounts.SequenceEqual(cDu.RejectionReasonCounts),
            "W6-W5: Replay == Cloud DynamicUniverseTelemetry summary counts and rejection reason maps match bit-for-bit");
    }

    private static void TestR2AuditRegressionWitnesses(Action<bool, string> check)
    {
        // W11 & W14 (R1-M1): Clean full reset in ReconstructFromBrokerLedger (ShadowReplay, CrossMarket, MhTsr, _lastBarTimestampUtcMs, _lastBarBySymbol).
        {
            var t0 = new DateTimeOffset(2025, 2, 3, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            const long stepMs = 3_600_000L;
            var adp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_R1M1", requireMatureSignal: false));
            var ledger = MakeFreshLedger(t0, 1_000m);
            adp.ReconstructFromBrokerLedger(ledger);

            for (var i = 0; i < 10; i++)
            {
                var ts = t0 + i * stepMs;
                var bid = 1.1000m + i * 0.0010m;
                var b = MakeCloudBar(ts, "EURUSD", bid, bid + 0.0001m);
                adp.EvaluateClosedBarTimestamp(ts, new[] { b }, ledger with { CapturedAtUtcMs = ts },
                    candidateOverride: (q, _) => MakeCandidateFromCloud(q, 0.0020m, 0.0030m));
            }
            var preRestart = adp.BuildDiagnosticSnapshot();
            check(preRestart.ShadowCounterfactual.MaturedEpisodes > 0 && preRestart.CrossMarket.ActiveSymbols == 1,
                "W6-R1-M1 (W11): Pre-restart session populated ShadowReplay and CrossMarket");

            // Simulate stop/restart reconstruction
            var restartTs = t0 + 12 * stepMs;
            var recon = adp.ReconstructFromBrokerLedger(ledger with { CapturedAtUtcMs = restartTs });
            var postRestart = adp.BuildDiagnosticSnapshot();
            check(recon.State == CloudStatelessOperationalState.Operational &&
                  postRestart.LastBarTimestampUtcMs == long.MinValue &&
                  postRestart.ShadowCounterfactual.PendingEpisodes == 0 &&
                  postRestart.ShadowCounterfactual.MaturedEpisodes == 0 &&
                  postRestart.ShadowCounterfactual.EnqueuedEpisodes == 0 &&
                  postRestart.CrossMarket.ActiveSymbols == 0 &&
                  postRestart.CrossMarket.ClosedTimestampCount == 0,
                $"W6-R1-M1 (W11): ReconstructFromBrokerLedger resets all derived session state cleanly (pend={postRestart.ShadowCounterfactual.PendingEpisodes}, mat={postRestart.ShadowCounterfactual.MaturedEpisodes}, cmSym={postRestart.CrossMarket.ActiveSymbols})");

            // W14: WarmupClosedBars with 5 historical bars older than pre-restart last timestamp must feed all 5/5 bars.
            var warmupSteps = new List<(long TimestampUtcMs, IReadOnlyList<CloudBarQuote> Bars)>();
            for (var i = 0; i < 5; i++)
            {
                var wts = t0 + i * stepMs;
                var wbid = 1.1000m + i * 0.0005m;
                warmupSteps.Add((wts, new[] { MakeCloudBar(wts, "EURUSD", wbid, wbid + 0.0001m) }));
            }
            var fed = adp.WarmupClosedBars(warmupSteps);
            check(fed == 5 && adp.BuildDiagnosticSnapshot().CrossMarket.ClosedTimestampCount == 5,
                $"W6-R1-M1 (W14): WarmupClosedBars feeds all 5/5 historical bars after ReconstructFromBrokerLedger (fed={fed})");

            // First EvaluateClosedBarTimestamp after restart must NOT throw Out-of-order bar index!
            var postTs = t0 + 6 * stepMs;
            var postBar = MakeCloudBar(postTs, "EURUSD", 1.1050m, 1.1051m);
            var postEval = adp.EvaluateClosedBarTimestamp(postTs, new[] { postBar }, ledger with { CapturedAtUtcMs = postTs },
                candidateOverride: (q, _) => MakeCandidateFromCloud(q, 0.0020m, 0.0030m));
            check(postEval.State == CloudStatelessOperationalState.Operational && postEval.Decisions.Count == 1,
                "W6-R1-M1 (W11): First EvaluateClosedBarTimestamp after ReconstructFromBrokerLedger succeeds without Out-of-order bar index exception");
        }

        // W13 (R1-M2): AccountPreciseLeverage=30m without DynamicLeverageTiers must NOT override upward a 2x symbol leverage (BTCUSD).
        {
            var t0 = new DateTimeOffset(2025, 2, 3, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            // BTCUSD: Mid=50,005, EurPerUnitPerPrice=1, MinVol=0.01 -> Notional=500.05 EUR.
            // MarginPerUnitEur=25,000 -> Implied symbol leverage = 2.0x -> real min-lot margin = 250 EUR = 62.5% of 400 EUR equity (> 40% cap!).
            var rBtc = MakeReplayBar(t0, "BTCUSD", 50_000m, 50_010m, eurPerUnitPerPrice: 1.0m,
                minVol: 0.01m, stepVol: 0.01m, maxVol: 1.0m, marginPerUnitEur: 25_000m,
                entryCostPerUnitEur: 5m, closeCostPerUnitEur: 5m, minCommEur: 0m, slippage: 5m)
                with { AccountPreciseLeverage = 30m, DynamicLeverageTiers = null };
            var cBtc = MakeCloudBar(t0, "BTCUSD", 50_000m, 50_010m, eurPerUnitPerPrice: 1.0m,
                minVol: 0.01m, stepVol: 0.01m, maxVol: 1.0m, marginPerUnitEur: 25_000m,
                entryCostPerUnitEur: 5m, closeCostPerUnitEur: 5m, minCommEur: 0m, slippage: 5m)
                with { AccountPreciseLeverage = 30m, DynamicLeverageTiers = null };

            var coreSpec = CleanSlateDynamicUniverseGate.BuildSymbolSpec(
                rBtc.Symbol, rBtc.Factor, rBtc.Bid, rBtc.Ask, rBtc.EurPerUnitPerPrice,
                rBtc.MinVolumeUnits, rBtc.VolumeStepUnits, rBtc.MaxVolumeUnits, rBtc.MarginPerUnitEur,
                rBtc.EntryCostPerUnitEur, rBtc.CloseCostPerUnitEur, rBtc.MinimumCommissionEur,
                rBtc.PnlConversionFeeRate, rBtc.AccountPreciseLeverage, rBtc.DynamicLeverageTiers,
                rBtc.SwapPerDayPerUnitEur, rBtc.RolloverUtcMinute, rBtc.TripleSwapWeekday,
                rBtc.ChargeSwapAtWeekends, rBtc.CanCrossClose, rBtc.MarketIsOpened, 1, t0,
                rBtc.AdverseSlippagePrice, rBtc.GapFractionQ99, rBtc.QuoteAsset,
                MakeCandidateFromReplay(rBtc, 500m, 1_500m), null, 4, 0m);
            var coreEval = DynamicUniverseEligibilityEngine.Evaluate(
                new DynamicUniverseAccountState(400m, 400m, 0m, 400m, t0),
                new[] { coreSpec },
                CleanSlateDynamicUniverseGate.CreateRuntimeDefaultConfig());
            var coreAssessment = coreEval.AllAssessments[0];
            check(!coreAssessment.Eligible &&
                  coreAssessment.RejectionReason == "REJECT_UNFEASIBLE_MIN_LOT_MARGIN" &&
                  coreAssessment.EffectiveLeverage <= 2.01m &&
                  coreAssessment.MinLotMarginEur >= 249m,
                $"W6-R1-M2 (W13): Core caps leverage at implied ~2x (effLev={coreAssessment.EffectiveLeverage:F2}, margin={coreAssessment.MinLotMarginEur:F2}, reason={coreAssessment.RejectionReason})");

            var rRes = CleanSlateReplayRunner.Run(
                CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 400m, "W6_R1M2_REPLAY"),
                new[] { rBtc },
                candidateOverride: (b, _) => MakeCandidateFromReplay(b, 500m, 1_500m));
            var adp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_R1M2_CLOUD", requireMatureSignal: false));
            var ledger = MakeFreshLedger(t0, 400m);
            adp.ReconstructFromBrokerLedger(ledger);
            var cRes = adp.EvaluateClosedBarTimestamp(t0, new[] { cBtc }, ledger,
                candidateOverride: (b, _) => MakeCandidateFromCloud(b, 500m, 1_500m));

            check(rRes.Decisions.Count == 1 && !rRes.Decisions[0].Admitted &&
                  rRes.Decisions[0].Reason == "UNIVERSE_INELIGIBLE:REJECT_UNFEASIBLE_MIN_LOT_MARGIN" &&
                  cRes.Decisions.Count == 1 && !cRes.Decisions[0].Admitted &&
                  cRes.Decisions[0].Reason == "UNIVERSE_INELIGIBLE:REJECT_UNFEASIBLE_MIN_LOT_MARGIN",
                $"W6-R1-M2 (W13): Replay and Cloud reject 2x BTCUSD fail-closed at 400 EUR even with AccountPreciseLeverage=30m (replay={rRes.Decisions[0].Reason}, cloud={cRes.Decisions[0].Reason})");
        }

        // W12 (R1-M3): ChargeSwapAtWeekends=true propagates through BuildSymbolSpec & CausalFinancingCostEstimator (Fri 20:00 + 72h = 3 rollover days, not 1).
        {
            // Friday 2025-02-07 20:00 UTC + 72h = Monday 2025-02-10 20:00 UTC -> crosses Fri 22:00, Sat 22:00, Sun 22:00 (3 days if 7/7, 1 day if 5/7).
            var friEve = new DateTimeOffset(2025, 2, 7, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            var rBtc7 = MakeReplayBar(friEve, "BTCUSD", 50_000m, 50_010m, eurPerUnitPerPrice: 1.0m,
                minVol: 0.01m, stepVol: 0.01m, maxVol: 1.0m, marginPerUnitEur: 25_000m,
                entryCostPerUnitEur: 1m, closeCostPerUnitEur: 1m, minCommEur: 0m, slippage: 1m)
                with { SwapPerDayPerUnitEur = 100m, RolloverUtcMinute = 1320, ChargeSwapAtWeekends = true };
            var cBtc7 = MakeCloudBar(friEve, "BTCUSD", 50_000m, 50_010m, eurPerUnitPerPrice: 1.0m,
                minVol: 0.01m, stepVol: 0.01m, maxVol: 1.0m, marginPerUnitEur: 25_000m,
                entryCostPerUnitEur: 1m, closeCostPerUnitEur: 1m, minCommEur: 0m, slippage: 1m)
                with { SwapPerDayPerUnitEur = 100m, RolloverUtcMinute = 1320, ChargeSwapAtWeekends = true };

            var spec7 = CleanSlateDynamicUniverseGate.BuildSymbolSpec(
                rBtc7.Symbol, rBtc7.Factor, rBtc7.Bid, rBtc7.Ask, rBtc7.EurPerUnitPerPrice,
                rBtc7.MinVolumeUnits, rBtc7.VolumeStepUnits, rBtc7.MaxVolumeUnits, rBtc7.MarginPerUnitEur,
                rBtc7.EntryCostPerUnitEur, rBtc7.CloseCostPerUnitEur, rBtc7.MinimumCommissionEur,
                rBtc7.PnlConversionFeeRate, rBtc7.AccountPreciseLeverage, rBtc7.DynamicLeverageTiers,
                rBtc7.SwapPerDayPerUnitEur, rBtc7.RolloverUtcMinute, rBtc7.TripleSwapWeekday,
                chargeSwapAtWeekends: true, rBtc7.CanCrossClose, rBtc7.MarketIsOpened, 1, friEve,
                rBtc7.AdverseSlippagePrice, rBtc7.GapFractionQ99, rBtc7.QuoteAsset,
                MakeCandidateFromReplay(rBtc7, 500m, 1_000m), null, horizonHours: 72, 0m);
            var spec5 = CleanSlateDynamicUniverseGate.BuildSymbolSpec(
                rBtc7.Symbol, rBtc7.Factor, rBtc7.Bid, rBtc7.Ask, rBtc7.EurPerUnitPerPrice,
                rBtc7.MinVolumeUnits, rBtc7.VolumeStepUnits, rBtc7.MaxVolumeUnits, rBtc7.MarginPerUnitEur,
                rBtc7.EntryCostPerUnitEur, rBtc7.CloseCostPerUnitEur, rBtc7.MinimumCommissionEur,
                rBtc7.PnlConversionFeeRate, rBtc7.AccountPreciseLeverage, rBtc7.DynamicLeverageTiers,
                rBtc7.SwapPerDayPerUnitEur, rBtc7.RolloverUtcMinute, rBtc7.TripleSwapWeekday,
                chargeSwapAtWeekends: false, rBtc7.CanCrossClose, rBtc7.MarketIsOpened, 1, friEve,
                rBtc7.AdverseSlippagePrice, rBtc7.GapFractionQ99, rBtc7.QuoteAsset,
                MakeCandidateFromReplay(rBtc7, 500m, 1_000m), null, horizonHours: 72, 0m);

            var eval7 = DynamicUniverseEligibilityEngine.Evaluate(
                new DynamicUniverseAccountState(5_000m, 5_000m, 0m, 5_000m, friEve),
                new[] { spec7 }, CleanSlateDynamicUniverseGate.CreateRuntimeDefaultConfig()).AllAssessments[0];
            var eval5 = DynamicUniverseEligibilityEngine.Evaluate(
                new DynamicUniverseAccountState(5_000m, 5_000m, 0m, 5_000m, friEve),
                new[] { spec5 }, CleanSlateDynamicUniverseGate.CreateRuntimeDefaultConfig()).AllAssessments[0];

            check(Math.Abs(eval7.CausalAdverseSwapBps - 59.994d) < 0.05d &&
                  Math.Abs(eval5.CausalAdverseSwapBps - 19.998d) < 0.05d &&
                  !eval7.Eligible && eval7.RejectionReason == "REJECT_COST_EXCEEDS_CAP" &&
                  eval5.Eligible,
                $"W6-R1-M3 (W12): ChargeSwapAtWeekends=true charges 3 rollover days over weekend (~60bps -> REJECT_COST_EXCEEDS_CAP) vs 1 day (~20bps -> Eligible) (swap7={eval7.CausalAdverseSwapBps:F2}, swap5={eval5.CausalAdverseSwapBps:F2})");

            // Replay & Cloud parity with 72h horizon via MhTsrConfig or candidate override (use MhTsrConfig with horizon 72 or check Replay/Cloud with 72h)
            // Also verify direct Replay & Cloud rejection at 4h with higher daily swap or 72h via CausalFinancingCostEstimator parity:
            var directCount7 = CausalFinancingCostEstimator.CountEffectiveSwapDays(friEve, 72, DayOfWeek.Wednesday, 22, chargeWeekends: true);
            var directCount5 = CausalFinancingCostEstimator.CountEffectiveSwapDays(friEve, 72, DayOfWeek.Wednesday, 22, chargeWeekends: false);
            check(directCount7 == 3 && directCount5 == 1,
                $"W6-R1-M3 (W12): CountEffectiveSwapDays weekend parity exact (7/7={directCount7}, 5/7={directCount5})");

            // Verify Replay & Cloud end-to-end reject when Friday 20:00 -> Saturday 22:00 (28h, crossing Fri+Sat = 2 days = 40 bps > 35 bps cap) on 28h MhTsr horizon OR via 4h horizon crossing Saturday 22:00 UTC!
            var satEve = new DateTimeOffset(2025, 2, 8, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(); // Sat 20:00 UTC + 4h = Sun 00:00 UTC -> crosses Sat 22:00 UTC!
            var rBtcSat = rBtc7 with { TimestampUtcMs = satEve, SwapPerDayPerUnitEur = 200m }; // 40 bps/day -> 40 bps on Sat rollover (> 35 bps cap!) if chargeWeekends=true, 0 bps if false
            var cBtcSat = cBtc7 with { TimestampUtcMs = satEve, SwapPerDayPerUnitEur = 200m };
            var rSat = CleanSlateReplayRunner.Run(
                CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 5_000m, "W6_R1M3_SAT"),
                new[] { rBtcSat },
                candidateOverride: (b, _) => MakeCandidateFromReplay(b, 500m, 1_000m));
            var adpSat = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_R1M3_CLOUD", requireMatureSignal: false));
            var ledSat = MakeFreshLedger(satEve, 5_000m);
            adpSat.ReconstructFromBrokerLedger(ledSat);
            var cSat = adpSat.EvaluateClosedBarTimestamp(satEve, new[] { cBtcSat }, ledSat,
                candidateOverride: (b, _) => MakeCandidateFromCloud(b, 500m, 1_000m));
            check(!rSat.Decisions[0].Admitted && rSat.Decisions[0].Reason == "UNIVERSE_INELIGIBLE:REJECT_COST_EXCEEDS_CAP" &&
                  !cSat.Decisions[0].Admitted && cSat.Decisions[0].Reason == "UNIVERSE_INELIGIBLE:REJECT_COST_EXCEEDS_CAP",
                $"W6-R1-M3 (W12): Replay and Cloud both honor ChargeSwapAtWeekends=true on Saturday rollover (replay={rSat.Decisions[0].Reason}, cloud={cSat.Decisions[0].Reason})");
        }

        // W17 (R1-m1): WarmupMhTsrFromBars (Cloud) matches WarmupMhTsrFromBarHistory (Replay) bit-exact on CrossMarket & observed bars.
        {
            var t0 = new DateTimeOffset(2025, 2, 3, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            const long stepMs = 3_600_000L;
            var rHist = new List<CleanSlateReplayBar>();
            var cHist = new List<CloudBarQuote>();
            for (var i = 0; i < 6; i++)
            {
                var ts = t0 + i * stepMs;
                var eur = 1.1000m + i * 0.0012m;
                var jpy = 150.00m - i * 0.15m;
                rHist.Add(MakeReplayBar(ts, "EURUSD", eur, eur + 0.0001m));
                rHist.Add(MakeReplayBar(ts, "USDJPY", jpy, jpy + 0.02m, eurPerUnitPerPrice: 0.006m, slippage: 0.01m));
                cHist.Add(MakeCloudBar(ts, "EURUSD", eur, eur + 0.0001m));
                cHist.Add(MakeCloudBar(ts, "USDJPY", jpy, jpy + 0.02m, eurPerUnitPerPrice: 0.006m, slippage: 0.01m));
            }

            var rSess = new CleanSlateCoreSession(
                CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 1_000m, "W6_W17_REPLAY"));
            rSess.WarmupMhTsrFromBarHistory(rHist);
            var rCm = rSess.BuildResult().CrossMarketTelemetry!;

            var cAdp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W6_W17_CLOUD", requireMatureSignal: false));
            cAdp.ReconstructFromBrokerLedger(MakeFreshLedger(t0 + 10 * stepMs, 1_000m));
            cAdp.WarmupMhTsrFromBars(cHist);
            var cCm = cAdp.BuildDiagnosticSnapshot().CrossMarket;

            check(rCm.ClosedTimestampCount == 6 && cCm.ClosedTimestampCount == 6 &&
                  rCm.ActiveSymbols == 2 && cCm.ActiveSymbols == 2 &&
                  rCm.LatestTimestampUtcMs == cCm.LatestTimestampUtcMs &&
                  Math.Abs(rCm.FactorUsd - cCm.FactorUsd) < 1e-12d &&
                  Math.Abs(rCm.GlobalVolatility - cCm.GlobalVolatility) < 1e-12d,
                $"W6-R1-m1 (W17): Cloud WarmupMhTsrFromBars == Replay WarmupMhTsrFromBarHistory bit-exact (ts={cCm.ClosedTimestampCount}, sym={cCm.ActiveSymbols}, F_USD={cCm.FactorUsd:F6})");
        }
    }
}
