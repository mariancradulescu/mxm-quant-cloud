// MXM Val 5 R2 — Custody Evaluation Wiring & R1 Adversarial Regression Checks.
// Synthetic checks only; economic status remains UNDEMONSTRATED.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class Val5CustodyEvalWiringChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const long Hour = 3_600_000L;
        const long BaseTs = 1_735_689_600_000L; // 2025-01-01T00:00:00Z

        // 1. MC-30 ObserveIntrabarFloatingPeak & MC-31 C1/C4 strict parity config verification.
        {
            var cfgWithMfe = CleanSlateReplayConfig.CreateStrictBrokerParity(
                OperationalCapitalMode.HistoricalQualification,
                300m,
                "VAL5_SYNTHETIC",
                includeCausalSwapInSignalCostBps: true,
                usePortfolioCandidateRanking: true,
                crossMarketConfig: new CrossMarketConfig(),
                shadowReplayConfig: new ShadowReplayConfig());
            check(cfgWithMfe.ObserveIntrabarFloatingPeak && cfgWithMfe.MinimumCommissionPerSide && cfgWithMfe.UseCalendarRolloverSwap,
                "VAL5_STRICT_PARITY_CONFIG_ENABLES_MC30_GUARDS");
            check(cfgWithMfe.IncludeCausalSwapInSignalCostBps && cfgWithMfe.UsePortfolioCandidateRanking,
                "VAL5_STRICT_PARITY_CONFIG_ENABLES_MC31_C1_C4");
        }

        // 2. MC-31 CrossMarket + ShadowCounterfactualReplay combined causal lifecycle (bounded, finite, horizon-aware swap).
        {
            var cm = new CrossMarketIntelligenceEngine();
            var shadow = new ShadowCounterfactualReplay(new ShadowReplayConfig { MaxPendingEpisodes = 32, MinMaturedEpisodes = 5 });
            var fin = new CausalFinancingProfile(-1.2d, -0.8d, DayOfWeek.Wednesday, 21, false, BaseTs);
            var maturedTotal = 0;

            for (var i = 0; i < 40; i++)
            {
                var ts = BaseTs + i * Hour;
                var pxEur = 1.1000m + 0.0005m * (i % 7 - 3);
                var pxUsdJpy = 150.00m + 0.10m * (i % 5 - 2);
                cm.OnTimestampClosed(ts, new[]
                {
                    new CrossMarketBar("EURUSD", "fx", ts, pxEur),
                    new CrossMarketBar("USDJPY", "fx", ts, pxUsdJpy),
                });
                var quotes = new Dictionary<string, ShadowClosedQuote>(StringComparer.Ordinal)
                {
                    ["EURUSD"] = new ShadowClosedQuote("EURUSD", pxEur, 0.8d, 0.7d, 0d, 0.5d, 0d),
                    ["USDJPY"] = new ShadowClosedQuote("USDJPY", pxUsdJpy, 1.0d, 0.7d, 0d, 0.5d, 0d),
                };
                maturedTotal += shadow.OnBarClosed(i + 1, quotes).Count;

                var ctx = cm.GetSymbolContext("EURUSD");
                shadow.EnqueueEpisode(new ShadowEpisodeCandidate(
                    "EURUSD", 1, 4, pxEur, 2.5d,
                    new[] { 5.0d, 1.2d, 15.0d, ctx.FactorUsd, ctx.FactorRisk, ctx.FactorEnergy, ctx.GlobalVolatility * 10_000d, ctx.AverageAbsoluteCorrelation },
                    new[] { 5.0d, 1.2d, 4.0d },
                    i + 1, i + 5, ts, fin));
            }

            check(maturedTotal > 0 && shadow.MaturedCount == maturedTotal, "VAL5_SHADOW_REPLAY_MATURES_CAUSALLY");
            check(shadow.PendingCount <= shadow.MaxPendingEpisodes, "VAL5_SHADOW_REPLAY_BOUNDED_MEMORY");
            check(shadow.AreWeightsFinite(), "VAL5_SHADOW_REPLAY_FINITE_WEIGHTS");
            check(cm.LatestState.ActiveSymbols == 2 && cm.LatestState.TimestampUtcMs == BaseTs + 39 * Hour,
                "VAL5_CROSSMARKET_TELEMETRY_ACTIVE_AND_CAUSAL");
        }

        // 3. R1-M3 (W-M3a + W-M3b): DynamicUniverseEligibilityEngine on mixed FX+Crypto universe & EURUSD at 300 EUR.
        {
            var cm = new CrossMarketIntelligenceEngine();
            var tsFxClose = BaseTs + 200 * Hour;
            var tsCryptoLater = tsFxClose + 4 * Hour; // BTCUSD trades 4h into weekend after EURUSD closed
            cm.OnTimestampClosed(tsFxClose, new[]
            {
                new CrossMarketBar("EURUSD", "fx", tsFxClose, 1.1000m),
                new CrossMarketBar("BTCUSD", "crypto", tsFxClose, 95_000m),
            });
            cm.OnTimestampClosed(tsCryptoLater, new[]
            {
                new CrossMarketBar("BTCUSD", "crypto", tsCryptoLater, 95_500m),
            });

            var fin = new CausalFinancingProfile(-0.5d, -0.5d, DayOfWeek.Wednesday, 21, false, tsFxClose);
            var cfg = new DynamicUniverseEligibilityConfig
            {
                MaxRiskPerPositionFraction = 0.14m, // aligned with NativeContinuousRiskAllocator (50% of 28% DD headroom)
                RequirePositiveExpectedNetEdge = false,
                RequireCanCrossClose = false,
                RequireCanonicalDailySwapSchedule = true,
                MinValidHistoryBars = 120,
            };

            // W-M3b: EURUSD at 300 EUR with real causal stop (0.002d) + fx gap floor (0.020m) is ELIGIBLE (no false REJECT_UNFEASIBLE_MIN_LOT_RISK).
            var resOpen = DynamicUniverseEligibilityEngine.Evaluate(
                new DynamicUniverseAccountState(300m, 300m, 0m, 300m, tsFxClose),
                new[]
                {
                    new DynamicUniverseSymbolSpec(
                        "EURUSD", PepperstoneAssetClass.FxMajor, "FX_USD", 1.0999m, 1.1001m, 0.9090m,
                        1000m, 1000m, 10_000_000m, 0.00003m, 0m, 0.005m, 30m, null,
                        fin, true, true, true, 200, tsFxClose, 0.002d, 0.5d, 0.020m, 0d, 0, 24),
                },
                cfg);
            check(resOpen.AccountStateValid && resOpen.SelectedSymbols.Count == 1 && resOpen.SelectedSymbols[0].Symbol == "EURUSD",
                "VAL5_R1_M3_WM3B_EURUSD_ELIGIBLE_AT_300EUR_NO_FALSE_RISK_REJECT");

            // W-M3a: When BTCUSD trades 4h later, closed EURUSD has MarketIsOpened=false -> REJECT_MARKET_CLOSED (NEVER false REJECT_STALE_QUOTE).
            var resMixed = DynamicUniverseEligibilityEngine.Evaluate(
                new DynamicUniverseAccountState(300m, 300m, 0m, 300m, tsCryptoLater),
                new[]
                {
                    new DynamicUniverseSymbolSpec(
                        "EURUSD", PepperstoneAssetClass.FxMajor, "FX_USD", 1.0999m, 1.1001m, 0.9090m,
                        1000m, 1000m, 10_000_000m, 0.00003m, 0m, 0.005m, 30m, null,
                        fin, true, true, false, 200, tsFxClose, 0.002d, 0.5d, 0.020m, 0d, 0, 24),
                },
                cfg,
                cm);
            check(resMixed.AccountStateValid && resMixed.AllAssessments.Count == 1 &&
                  !resMixed.AllAssessments[0].Eligible &&
                  resMixed.AllAssessments[0].RejectionReason == "REJECT_MARKET_CLOSED",
                "VAL5_R1_M3_WM3A_CLOSED_FX_IN_MIXED_UNIVERSE_REJECTS_MARKET_CLOSED_NOT_STALE");
        }

        // 4. R1-B1: CleanSlateFitnessEvaluator fail-closed on negative net profit and DD >= 30% (never asserts sparse HARD21 pass).
        {
            var ddBreach = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
                NetProfitEur: 50m,
                InitialEquityEur: 300m,
                MaxEquityDrawdownFraction: 0.30m,
                MaxBalanceDrawdownFraction: 0.10m,
                TotalTrades: 25,
                WinningTrades: 18,
                LosingTrades: 7,
                ProfitFactor: 2.0d));
            check(!ddBreach.SearchEligible && ddBreach.Score == CleanSlateFitnessEvaluator.DisqualifiedScore,
                "VAL5_R1_B1_FITNESS_DISQUALIFIES_DD_AT_OR_ABOVE_30PCT");

            var negNet = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
                NetProfitEur: -10m,
                InitialEquityEur: 300m,
                MaxEquityDrawdownFraction: 0.05m,
                MaxBalanceDrawdownFraction: 0.05m,
                TotalTrades: 25,
                WinningTrades: 10,
                LosingTrades: 15,
                ProfitFactor: 0.8d));
            check(!negNet.SearchEligible && negNet.Score == CleanSlateFitnessEvaluator.DisqualifiedScore,
                "VAL5_R1_B1_FITNESS_DISQUALIFIES_NON_POSITIVE_NET");
        }

        // 5. SEM-B2: Canonical CleanSlateFitnessEvaluator parity checks (explicit window dead week,
        //    BuildSystemWeeksFromBarTimestamps, OpenPositionIds, IsHard21EligibleExitReason).
        {
            const long Day = 24L * Hour;
            const long Mon1 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z (Monday)
            const long Mon3 = Mon1 + 14 * Day;    // 2025-01-20T00:00:00Z (2 full ISO weeks)

            check(CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("HORIZON", requireNonEmpty: true) &&
                  CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("STOP", requireNonEmpty: true) &&
                  !CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("END_OF_WINDOW", requireNonEmpty: true) &&
                  !CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("FLOOR_GUARD_PENDING_AT_END", requireNonEmpty: true) &&
                  !CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("PARTIAL_REDUCTION", requireNonEmpty: true) &&
                  !CleanSlateFitnessEvaluator.IsHard21EligibleExitReason("", requireNonEmpty: true),
                "VAL5_SEM_B2_CANONICAL_EXIT_REASON_FILTER");

            var trades = new List<CleanSlateFitnessTradePoint>();
            for (var i = 0; i < 21; i++)
                trades.Add(new CleanSlateFitnessTradePoint(Mon1 + (i + 1) * Hour, 1m, "EURUSD", $"P{i}", true, true, false, false, "HORIZON"));
            trades.Add(new CleanSlateFitnessTradePoint(Mon1 + 2 * Day, 50m, "EURUSD", "P_EOW", false, true, false, false, "END_OF_WINDOW"));
            trades.Add(new CleanSlateFitnessTradePoint(Mon1 + 3 * Day, 40m, "EURUSD", "P_FGP", false, true, false, false, "FLOOR_GUARD_PENDING_AT_END"));

            // 5a. Explicit 2-week window where week 2 has 0 trades -> dead week MUST disqualify.
            var deadWeek = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
                NetProfitEur: 21m,
                InitialEquityEur: 300m,
                MaxEquityDrawdownFraction: 0.05m,
                MaxBalanceDrawdownFraction: 0.04m,
                TotalTrades: 21,
                WinningTrades: 21,
                LosingTrades: 0,
                ProfitFactor: double.PositiveInfinity,
                ClosedTrades: trades,
                EvaluationStartUtcMs: Mon1,
                EvaluationEndUtcMs: Mon3));
            check(!deadWeek.SearchEligible &&
                  !deadWeek.Hard21AllEligibleWeeksMet &&
                  deadWeek.EligibleWeeksCount == 2 &&
                  deadWeek.EligibleWeeksMeetingHard21 == 1 &&
                  deadWeek.MinEligibleWeekRoundTrips == 0 &&
                  deadWeek.CompleteRoundTrips == 21 &&
                  deadWeek.ExcludedNonCompleteEntries == 2,
                "VAL5_SEM_B2_EXPLICIT_WINDOW_CATCHES_DEAD_ZERO_TRADE_WEEK");

            // 5b. BuildSystemWeeksFromBarTimestamps marks full Mon-Fri week eligible & partial boundary week ineligible.
            var bars = new List<long>();
            for (var d = 0; d < 5; d++) bars.Add(Mon1 + d * Day + 12 * Hour); // Full Mon-Fri week 1
            bars.Add(Mon1 + 7 * Day + 12 * Hour);                            // Partial week 2 (Mon only)
            var sysWeeks = CleanSlateFitnessEvaluator.BuildSystemWeeksFromBarTimestamps(bars);
            var barPass = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
                NetProfitEur: 21m,
                InitialEquityEur: 300m,
                MaxEquityDrawdownFraction: 0.05m,
                MaxBalanceDrawdownFraction: 0.04m,
                TotalTrades: 21,
                WinningTrades: 21,
                LosingTrades: 0,
                ProfitFactor: double.PositiveInfinity,
                ClosedTrades: trades,
                SystemWeeks: sysWeeks));
            check(barPass.SearchEligible &&
                  barPass.Hard21AllEligibleWeeksMet &&
                  barPass.EligibleWeeksCount == 1 &&
                  barPass.IneligibleWeeksCount == 1 &&
                  barPass.CompleteRoundTrips == 21,
                "VAL5_SEM_B2_BAR_DERIVED_SYSTEM_WEEKS_ELIGIBLE_AND_PARTIAL_INELIGIBLE");

            // 5c. OpenPositionIds excludes matching position (even with whitespace padding), dropping week below 21.
            var openExcl = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
                NetProfitEur: 20m,
                InitialEquityEur: 300m,
                MaxEquityDrawdownFraction: 0.05m,
                MaxBalanceDrawdownFraction: 0.04m,
                TotalTrades: 20,
                WinningTrades: 20,
                LosingTrades: 0,
                ProfitFactor: double.PositiveInfinity,
                ClosedTrades: trades,
                SystemWeeks: sysWeeks,
                OpenPositionIds: new[] { " P0 " }));
            check(!openExcl.SearchEligible &&
                  !openExcl.Hard21AllEligibleWeeksMet &&
                  openExcl.CompleteRoundTrips == 20 &&
                  openExcl.ExcludedNonCompleteEntries == 3,
                "VAL5_SEM_B2_OPEN_POSITION_IDS_EXCLUDES_INCOMPLETE_POSITIONS");
        }
        RunR2M1(check);
    }

    // R2-M1 (W-B1-NET): mirror of Wave2Eval BuildCleanSlateFitnessSummary fail-closed aggregation —
    // NET = MIN(all-closed NET, HARD21-eligible NET); terminal losses enter grossLosses/losingTrades; terminal gains never credited.
    private static CleanSlateFitnessReceipt EvaluateConservative(
        IReadOnlyList<(string Id, long ExitMs, string ExitReason, decimal NetEur)> cycles,
        IReadOnlyList<CleanSlateEligibleWeek> weeks, long start, long end)
    {
        decimal eligibleNet = 0m, allNet = 0m, gw = 0m, gl = 0m;
        int wins = 0, losses = 0, eligible = 0;
        var points = new List<CleanSlateFitnessTradePoint>();
        foreach (var c in cycles)
        {
            var ok = CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(c.ExitReason, requireNonEmpty: true);
            allNet += c.NetEur;
            if (ok)
            {
                eligible++; eligibleNet += c.NetEur;
                if (c.NetEur > 0m) { wins++; gw += c.NetEur; }
                else if (c.NetEur < 0m) { losses++; gl += -c.NetEur; }
            }
            else if (c.NetEur < 0m) { losses++; gl += Math.Abs(c.NetEur); }
            points.Add(new CleanSlateFitnessTradePoint(
                CloseTimeUtcMs: c.ExitMs, NetProfitEur: c.NetEur, Symbol: "EURUSD", PositionId: c.Id,
                IsCompleteRoundTrip: ok, IsLegitimatelyFunded: true, IsPartialReduction: false,
                IsSignalOnly: false, ExitReason: c.ExitReason));
        }
        var pf = gl > 0m ? (double)(gw / gl) : (wins > 0 ? double.PositiveInfinity : 0d);
        return CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: Math.Min(allNet, eligibleNet), InitialEquityEur: 300m,
            MaxEquityDrawdownFraction: 0.05m, MaxBalanceDrawdownFraction: 0.04m,
            TotalTrades: eligible, WinningTrades: wins, LosingTrades: losses, ProfitFactor: pf,
            ClosedTrades: points, SystemWeeks: weeks, EvaluationStartUtcMs: start, EvaluationEndUtcMs: end));
    }

    internal static void RunR2M1(Action<bool, string> check)
    {
        const long Hour = 3_600_000L, Day = 86_400_000L;
        const long mon1 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z Monday
        var bars = new List<long>();
        for (var d = 0; d < 5; d++) bars.Add(mon1 + d * Day + 12 * Hour);
        var weeks = CleanSlateFitnessEvaluator.BuildSystemWeeksFromBarTimestamps(bars);

        var lossMix = new List<(string, long, string, decimal)>();
        for (var i = 0; i < 21; i++) lossMix.Add(($"N_{i}", mon1 + (i + 1) * Hour, "HORIZON", 1m));
        lossMix.Add(("N_EOW", mon1 + 4 * Day, "END_OF_WINDOW", -50m));
        var r = EvaluateConservative(lossMix, weeks, mon1, mon1 + 7 * Day);
        check(!r.SearchEligible && r.NetProfitEur == -29m && r.Rejections.Contains("NON_POSITIVE_NET_PROFIT") &&
              r.CompleteRoundTrips == 21,
            "VAL5_R2_M1_W_B1_NET_TERMINAL_LOSS_NOT_HIDDEN");

        var rescue = new List<(string, long, string, decimal)>();
        for (var i = 0; i < 21; i++) rescue.Add(($"R_{i}", mon1 + (i + 1) * Hour, "HORIZON", i < 11 ? -1m : 1m));
        rescue.Add(("R_EOW", mon1 + 4 * Day, "END_OF_WINDOW", 500m));
        var r2 = EvaluateConservative(rescue, weeks, mon1, mon1 + 7 * Day);
        check(!r2.SearchEligible && r2.NetProfitEur == -1m && r2.Rejections.Contains("NON_POSITIVE_NET_PROFIT"),
            "VAL5_R2_M1_TERMINAL_GAIN_CANNOT_RESCUE_NON_POSITIVE_ELIGIBLE_NET");

        var flp = new List<(string, long, string, decimal)>();
        for (var i = 0; i < 21; i++) flp.Add(($"F_{i}", mon1 + (i + 1) * Hour, "HORIZON", 1m));
        flp.Add(("F_FGP", mon1 + 4 * Day, "FLOOR_GUARD_PENDING_AT_END", -50m));
        var r3 = EvaluateConservative(flp, weeks, mon1, mon1 + 7 * Day);
        check(!r3.SearchEligible && r3.NetProfitEur == -29m,
            "VAL5_R2_M1_FLOOR_GUARD_PENDING_AT_END_LOSS_NOT_HIDDEN");
    }
}
