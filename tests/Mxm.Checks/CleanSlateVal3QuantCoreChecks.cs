// MXM Val 3 — Unit & Adversarial Checks for Causal Quant Core:
//   * C1: CausalFinancingCostEstimator + MhTsrEngine swap-aware CostBps
//   * C4: PortfolioCandidateRanker (ExpectedNetEur / MarginalPortfolioWclEur,
//         fail-closed, max 1 net direction per symbol, permutation invariance)
//   * CrossMarketIntelligenceEngine (F_USD, F_RISK, F_ENERGY, G_VOL, G_DISP,
//         causal O(N^2) EWMA correlation, zero look-ahead, permutation invariance)
//   * ShadowCounterfactualReplay (strictly bounded FIFO queue, causal maturity,
//         zero-prior Bayesian-RLS + quadratic FTRL without Math.Exp)
// Synthetic checks only; economic value remains UNDEMONSTRATED.
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

public static class CleanSlateVal3QuantCoreChecks
{
    private const long HourMs = 3_600_000L;

    public static void Run(Action<bool, string> check)
    {
        CheckC1CausalSwapScheduleAndMhTsrRejection(check);
        CheckC4PortfolioRankingAndOppositeDirectionBan(check);
        CheckC4PermutationInvarianceAndCorrelationPenalty(check);
        CheckCrossMarketZeroLookaheadAndPermutationInvariance(check);
        CheckShadowReplayBoundedMemoryCausalMaturityAndFtrl(check);
        CheckReplayIntegrationStatelessDeterminism(check);
        CheckAuditR1RegressionsM1ThroughM4(check);
    }

    private static void CheckC1CausalSwapScheduleAndMhTsrRejection(Action<bool, string> check)
    {
        // 2025-01-07 is Tuesday; 2025-01-08 is Wednesday (triple swap at 21:00 UTC).
        var tue20Utc = new DateTimeOffset(2025, 1, 7, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var wed20Utc = new DateTimeOffset(2025, 1, 8, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var tue10Utc = new DateTimeOffset(2025, 1, 7, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        var tueDays = CausalFinancingCostEstimator.CountEffectiveSwapDays(tue20Utc, 4, DayOfWeek.Wednesday, 21);
        var wedDays = CausalFinancingCostEstimator.CountEffectiveSwapDays(wed20Utc, 4, DayOfWeek.Wednesday, 21);
        var intradayDays = CausalFinancingCostEstimator.CountEffectiveSwapDays(tue10Utc, 4, DayOfWeek.Wednesday, 21);

        check(tueDays == 1, "Val3_C1_TuesdayRolloverCounts1Day");
        check(wedDays == 3, "Val3_C1_WednesdayTripleSwapCounts3Days");
        check(intradayDays == 0, "Val3_C1_IntradayNoRolloverCounts0Days");

        // Adverse long swap (-5 bps/day), favorable short carry (+3 bps/day).
        var profile = new CausalFinancingProfile(SwapLongBpsPerDay: -5d, SwapShortBpsPerDay: 3d, TripleSwapDayOfWeek: DayOfWeek.Wednesday, RolloverHourUtc: 21);
        var wedLongAdverse = CausalFinancingCostEstimator.EstimateAdverseSwapBps(1, 4, wed20Utc, profile);
        var wedShortAdverse = CausalFinancingCostEstimator.EstimateAdverseSwapBps(-1, 4, wed20Utc, profile);
        check(Math.Abs(wedLongAdverse - 15d) < 1e-12d, "Val3_C1_WednesdayTripleLongSwapIs15Bps");
        check(wedShortAdverse == 0d, "Val3_C1_FavorableCarryNeverInflatesEdge");

        // End-to-end MhTsrEngine: generate a deterministic trending series so MhTsr produces a positive ScoreLowerBound
        // without swap, then verify that adding adverse swap pushes ScoreLowerBound <= 0 causally.
        var cfg = new MhTsrConfig { Horizons = new[] { 4, 24 }, LowerBoundZ = 1.0d, OverlapVarianceInflation = false };
        var engineNoSwap = new MhTsrEngine(cfg);
        var engineWithSwap = new MhTsrEngine(cfg);

        // Start on a Monday 00:00 UTC and step 260 hourly bars with a clean deterministic drift + tiny oscillation.
        var startMs = new DateTimeOffset(2025, 1, 6, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        decimal price = 100.0m;
        var heavySwap = new CausalFinancingProfile(SwapLongBpsPerDay: -200d, SwapShortBpsPerDay: -200d, TripleSwapDayOfWeek: DayOfWeek.Wednesday, RolloverHourUtc: 21, UseProrataFloorWhenNoRollover: true);

        bool sawPositiveWithoutSwapRejectedWithSwap = false;
        for (int i = 0; i < 260; i++)
        {
            var openMs = startMs + i * HourMs;
            // Smooth trend with deterministic micro-variation so variance is non-zero and trend is learnable.
            var step = (i % 5 == 0) ? 0.04m : 0.12m;
            price += step;
            var bar = new MhTsrBar(openMs, price);

            var sigNoSwap = engineNoSwap.OnTimestampClosed(openMs, new[] { new MhTsrSymbolBar("EURUSD", "FX", bar, 1.0d) });
            var sigWithSwap = engineWithSwap.OnTimestampClosed(openMs, new[] { new MhTsrSymbolBar("EURUSD", "FX", bar, 1.0d, heavySwap) });

            for (int k = 0; k < sigNoSwap.Count; k++)
            {
                var s0 = sigNoSwap[k];
                var s1 = sigWithSwap[k];
                if (s0.Direction != 0)
                {
                    check(s1.CostBps > s0.CostBps, "Val3_C1_MhTsrCostBpsIncludesSwap");
                    check(s1.ScoreLowerBound < s0.ScoreLowerBound, "Val3_C1_MhTsrScoreLowerWithSwap");
                    if (s0.ScoreLowerBound > 0d && s1.ScoreLowerBound <= 0d)
                        sawPositiveWithoutSwapRejectedWithSwap = true;
                }
            }
        }
        check(sawPositiveWithoutSwapRejectedWithSwap, "Val3_C1_PositiveGrossSignalRejectedWhenSwapEatsEdge");
    }

    private static void CheckC4PortfolioRankingAndOppositeDirectionBan(Action<bool, string> check)
    {
        // 1. Fail-closed on non-positive marginal risk, NaN/Inf, non-positive net, zero direction.
        var openBook = new List<PortfolioRiskExposure>
        {
            new("EURUSD", 1, 10d)
        };
        var candidates = new List<PortfolioCandidateInput>
        {
            new("EURUSD", 4, -1, 5.0d, 10.0d, 1.2d),           // opposite to open EURUSD LONG -> reject
            new("GBPUSD", 4, 1, 4.0d, 0.0d, 1.0d),             // StandaloneWcl <= 0 -> fail-closed
            new("USDJPY", 4, 1, 4.0d, double.NaN, 1.0d),       // NaN WCL -> fail-closed
            new("AUDUSD", 4, 1, -0.5d, 8.0d, 0.5d),            // ExpectedNet <= 0 -> fail-closed
            new("USDCAD", 4, 0, 3.0d, 8.0d, 0.5d),             // Direction == 0 -> fail-closed
            new("XAUUSD", 4, 1, 6.0d, 10.0d, 0.8d),            // ratio = 0.60 (LONG)
            new("XAUUSD", 24, -1, 3.0d, 10.0d, 1.5d),          // ratio = 0.30 (SHORT, higher ScoreLB but lower ratio -> opposite to winning XAUUSD LONG -> reject!)
            new("SpotCrude", 12, -1, 9.0d, 10.0d, 0.6d)        // ratio = 0.90 (best ratio, wins rank #1 despite lower ScoreLB)
        };

        var ranked = PortfolioCandidateRanker.RankCandidates(candidates, openBook);
        var eligible = ranked.Where(r => r.Eligible).ToList();

        check(eligible.Count == 2, "Val3_C4_ExactlyTwoEligibleCandidates");
        check(eligible[0].Candidate.Symbol == "SpotCrude", "Val3_C4_HighestNetPerMarginalWclRanksFirst");
        check(eligible[1].Candidate.Symbol == "XAUUSD" && eligible[1].Candidate.Direction == 1, "Val3_C4_XauLongWinsOverOppositeXauShort");

        var eurOpp = ranked.Single(r => r.Candidate.Symbol == "EURUSD");
        check(!eurOpp.Eligible && eurOpp.Reason == PortfolioCandidateRanker.ReasonRejectOppositeSymbolDirection, "Val3_C4_RejectOppositeToOpenPosition");

        var xauOpp = ranked.Single(r => r.Candidate.Symbol == "XAUUSD" && r.Candidate.Direction == -1);
        check(!xauOpp.Eligible && xauOpp.Reason == PortfolioCandidateRanker.ReasonRejectOppositeSymbolDirection, "Val3_C4_RejectOppositeSameStepMultiHorizon");

        var gbpZero = ranked.Single(r => r.Candidate.Symbol == "GBPUSD");
        check(!gbpZero.Eligible && gbpZero.Reason == PortfolioCandidateRanker.ReasonRejectNonPositiveMarginalRisk, "Val3_C4_FailClosedZeroWcl");

        var jpyNan = ranked.Single(r => r.Candidate.Symbol == "USDJPY");
        check(!jpyNan.Eligible && jpyNan.Reason == PortfolioCandidateRanker.ReasonRejectNonPositiveMarginalRisk, "Val3_C4_FailClosedNanWcl");

        var audNeg = ranked.Single(r => r.Candidate.Symbol == "AUDUSD");
        check(!audNeg.Eligible && audNeg.Reason == PortfolioCandidateRanker.ReasonRejectNonPositiveNet, "Val3_C4_FailClosedNegativeNet");

        var cadZero = ranked.Single(r => r.Candidate.Symbol == "USDCAD");
        check(!cadZero.Eligible && cadZero.Reason == PortfolioCandidateRanker.ReasonRejectZeroDirection, "Val3_C4_FailClosedZeroDirection");
    }

    private static void CheckC4PermutationInvarianceAndCorrelationPenalty(Action<bool, string> check)
    {
        var openBook = new List<PortfolioRiskExposure> { new("EURUSD", 1, 20d) };
        double Corr(string a, string b)
        {
            if ((a == "EURUSD" && b == "GBPUSD") || (a == "GBPUSD" && b == "EURUSD")) return 0.90d;
            return 0.0d;
        }

        // Identical ExpectedNetEur and StandaloneWclEur, but GBPUSD is 0.90 correlated with open EURUSD LONG,
        // while SpotCrude is uncorrelated -> SpotCrude must have strictly lower MarginalPortfolioWclEur and higher rank.
        var cA = new PortfolioCandidateInput("GBPUSD", 4, 1, 5.0d, 10.0d, 1.0d);
        var cB = new PortfolioCandidateInput("SpotCrude", 4, 1, 5.0d, 10.0d, 1.0d);
        var cC = new PortfolioCandidateInput("XAUUSD", 4, 1, 5.0d, 10.0d, 1.0d);

        var r1 = PortfolioCandidateRanker.RankCandidates(new[] { cA, cB, cC }, openBook, Corr);
        var r2 = PortfolioCandidateRanker.RankCandidates(new[] { cC, cA, cB }, openBook, Corr);
        var r3 = PortfolioCandidateRanker.RankCandidates(new[] { cB, cC, cA }, openBook, Corr);

        check(r1[0].Candidate.Symbol == "SpotCrude", "Val3_C4_UncorrelatedBeatsCorrelatedWithTieBreak");
        check(r1[2].Candidate.Symbol == "GBPUSD", "Val3_C4_HighCorrelationPenalizesMarginalWcl");
        check(r1[2].MarginalPortfolioWclEur > r1[0].MarginalPortfolioWclEur, "Val3_C4_CorrelatedMarginalWclStrictlyHigher");

        // Bit-exact permutation invariance
        for (int i = 0; i < r1.Count; i++)
        {
            check(r1[i].Candidate == r2[i].Candidate && r1[i].NetPerMarginalWclRatio == r2[i].NetPerMarginalWclRatio, $"Val3_C4_PermInvariant12_{i}");
            check(r1[i].Candidate == r3[i].Candidate && r1[i].NetPerMarginalWclRatio == r3[i].NetPerMarginalWclRatio, $"Val3_C4_PermInvariant13_{i}");
        }
    }

    private static void CheckCrossMarketZeroLookaheadAndPermutationInvariance(Action<bool, string> check)
    {
        var cfg = new CrossMarketConfig { VolatilityEwmaBars = 10, CorrelationEwmaBars = 15, MinCorrelationObservations = 10 };
        var cmBase = new CrossMarketIntelligenceEngine(cfg);
        var cmFutureAltered = new CrossMarketIntelligenceEngine(cfg);
        var cmPermuted = new CrossMarketIntelligenceEngine(cfg);

        var startMs = new DateTimeOffset(2025, 2, 3, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        const int splitT = 40;
        const int totalBars = 60;

        CrossMarketGlobalState baseAtT = default;
        CrossMarketGlobalState futureAtT = default;
        CrossMarketGlobalState permAtT = default;
        double baseCorrAtT = 0d, futureCorrAtT = 0d, permCorrAtT = 0d;

        decimal eur = 1.1000m, gbp = 1.2500m, us500 = 5000m, crude = 75m;
        for (int t = 0; t < totalBars; t++)
        {
            var ts = startMs + t * HourMs;
            var shock = (t % 7 == 0) ? 0.004m : (t % 3 == 0 ? -0.002m : 0.0015m);
            eur *= (1m + shock);
            gbp *= (1m + shock * 0.9m + 0.0002m);
            us500 *= (1m + shock * 1.3m);
            crude *= (1m - shock * 0.5m + 0.001m);

            var barsBase = new[]
            {
                new CrossMarketBar("EURUSD", "FX", ts, eur),
                new CrossMarketBar("GBPUSD", "FX", ts, gbp),
                new CrossMarketBar("US500", "INDEX", ts, us500),
                new CrossMarketBar("SpotCrude", "ENERGY", ts, crude)
            };

            // Future-altered series is identical for t <= splitT and diverges massively AFTER splitT
            var barsFuture = t <= splitT
                ? barsBase
                : new[]
                {
                    new CrossMarketBar("EURUSD", "FX", ts, eur * 1.5m),
                    new CrossMarketBar("GBPUSD", "FX", ts, gbp / 1.5m),
                    new CrossMarketBar("US500", "INDEX", ts, us500 * 1.5m),
                    new CrossMarketBar("SpotCrude", "ENERGY", ts, crude / 1.5m)
                };

            // Permuted input order
            var barsPerm = new[] { barsBase[3], barsBase[1], barsBase[0], barsBase[2] };

            var sBase = cmBase.OnTimestampClosed(ts, barsBase);
            var sFut = cmFutureAltered.OnTimestampClosed(ts, barsFuture);
            var sPerm = cmPermuted.OnTimestampClosed(ts, barsPerm);

            if (t == splitT)
            {
                baseAtT = sBase;
                futureAtT = sFut;
                permAtT = sPerm;
                baseCorrAtT = cmBase.GetCorrelation("EURUSD", "GBPUSD");
                futureCorrAtT = cmFutureAltered.GetCorrelation("EURUSD", "GBPUSD");
                permCorrAtT = cmPermuted.GetCorrelation("EURUSD", "GBPUSD");
            }
        }

        // Zero look-ahead: states at T are bit-identical regardless of future bars t > T
        check(baseAtT == futureAtT, "Val3_CrossMarket_ZeroLookaheadGlobalStateBitExact");
        check(baseCorrAtT == futureCorrAtT, "Val3_CrossMarket_ZeroLookaheadCorrelationBitExact");

        // Permutation invariance: bit-identical regardless of symbol input order
        check(baseAtT == permAtT, "Val3_CrossMarket_PermutationInvariantGlobalStateBitExact");
        check(baseCorrAtT == permCorrAtT, "Val3_CrossMarket_PermutationInvariantCorrelationBitExact");

        // Positive co-movement between EURUSD and GBPUSD yields positive EWMA correlation
        check(baseCorrAtT > 0.5d && baseCorrAtT <= 1.0d, "Val3_CrossMarket_PositiveCorrelationDetected");
        check(cmBase.GetCorrelation("EURUSD", "EURUSD") == 1.0d, "Val3_CrossMarket_SelfCorrelationIsOne");

        // Out-of-order timestamp must throw
        bool threw = false;
        try { cmBase.OnTimestampClosed(startMs, new[] { new CrossMarketBar("EURUSD", "FX", startMs, 1.1m) }); }
        catch (ArgumentException) { threw = true; }
        check(threw, "Val3_CrossMarket_RejectsOutOfOrderTimestamp");
    }

    private static void CheckShadowReplayBoundedMemoryCausalMaturityAndFtrl(Action<bool, string> check)
    {
        var cfg = new ShadowReplayConfig
        {
            MaxPendingEpisodes = 512,
            FeatureDimension = 4,
            NumExperts = 3,
            MinMaturedEpisodes = 20,
            ForgettingFactor = 0.998d,
            RidgeLambda = 10d,
            FtrlRegularization = 1d
        };
        var shadow = new ShadowCounterfactualReplay(cfg);

        // Zero-prior fail-closed before MinMaturedEpisodes
        var initialEval = shadow.EvaluateContext(new[] { 1d, 0.5d, -0.5d, 0.2d }, new[] { 10d, 0d, -5d });
        check(!initialEval.IsReady && initialEval.RlsPredictedNetBps == 0d && initialEval.LowerBoundNetBps == 0d, "Val3_Shadow_ZeroPriorFailClosedBeforeMaturity");

        // 1. Bounded memory stress test: enqueue 5,500 episodes without maturing them yet
        for (int i = 0; i < 5_500; i++)
        {
            var ok = shadow.EnqueueEpisode(new ShadowEpisodeCandidate(
                Symbol: "EURUSD",
                Direction: 1,
                HorizonBars: 4,
                EntryPrice: 1.1000m,
                ExpectedCostBps: 2.0d,
                Features: new[] { 0.5d, -0.2d, 0.1d, 0.3d },
                ExpertPredictionsBps: new[] { 15d, 0d, -20d },
                CreatedBarIndex: i,
                MaturityBarIndex: i + 10_000));
            check(ok, "Val3_Shadow_EnqueueSucceeds");
            check(shadow.PendingCount <= 512, "Val3_Shadow_PendingStrictlyBoundedAt512");
        }
        check(shadow.PendingCount == 512, "Val3_Shadow_PendingExactlyMaxCapacity");
        check(shadow.EvictedCount == 5_500 - 512, "Val3_Shadow_DeterministicFifoEvictionCount");

        // 2. Causal maturity & FTRL expert weighting (Expert 0 accurate, Expert 2 systematically wrong)
        var s2 = new ShadowCounterfactualReplay(cfg);
        var s2FutureAltered = new ShadowCounterfactualReplay(cfg);
        for (int bar = 1; bar <= 80; bar++)
        {
            // Enqueue episode maturing at bar + 4
            var ep = new ShadowEpisodeCandidate(
                Symbol: "EURUSD",
                Direction: 1,
                HorizonBars: 4,
                EntryPrice: 1.0000m,
                ExpectedCostBps: 2.0d,
                Features: new[] { 1.0d, 0.5d, 0.0d, 0.0d },
                ExpertPredictionsBps: new[] { 20.0d, 0.0d, -40.0d }, // Expert 0 predicts +20 bps net
                CreatedBarIndex: bar,
                MaturityBarIndex: bar + 4);
            s2.EnqueueEpisode(ep);
            s2FutureAltered.EnqueueEpisode(ep);

            // Realized close at +22 bps gross - 2 bps cost = +20 bps net (until bar 50; after bar 50 futureAltered diverges)
            var closeBase = 1.0022m;
            var closeAlt = bar > 50 ? 0.9500m : 1.0022m;

            var mBase = s2.OnBarClosed(bar, new Dictionary<string, ShadowClosedQuote>
            {
                ["EURUSD"] = new ShadowClosedQuote("EURUSD", closeBase, 1.0d, 0.5d, 0.5d, 0.0d)
            });
            var mAlt = s2FutureAltered.OnBarClosed(bar, new Dictionary<string, ShadowClosedQuote>
            {
                ["EURUSD"] = new ShadowClosedQuote("EURUSD", closeAlt, 1.0d, 0.5d, 0.5d, 0.0d)
            });

            // Zero look-ahead: before bar 5, NO episode may mature
            if (bar < 5)
                check(mBase.Count == 0, $"Val3_Shadow_NoPrematureResolutionAtBar{bar}");

            if (bar == 50)
            {
                var eBase = s2.EvaluateContext(new[] { 1.0d, 0.5d, 0.0d, 0.0d }, new[] { 20d, 0d, -40d });
                var eAlt = s2FutureAltered.EvaluateContext(new[] { 1.0d, 0.5d, 0.0d, 0.0d }, new[] { 20d, 0d, -40d });
                check(eBase.RlsPredictedNetBps == eAlt.RlsPredictedNetBps && eBase.FtrlAggregatedNetBps == eAlt.FtrlAggregatedNetBps,
                    "Val3_Shadow_ZeroLookaheadBitExactAtBar50");
            }
        }

        check(s2.AreWeightsFinite(), "Val3_Shadow_AllWeightsFinite");
        var finalEval = s2.EvaluateContext(new[] { 1.0d, 0.5d, 0.0d, 0.0d }, new[] { 20d, 0d, -40d });
        check(finalEval.IsReady, "Val3_Shadow_ReadyAfterMaturedEpisodes");
        check(finalEval.RlsPredictedNetBps > 5.0d, "Val3_Shadow_RlsLearnsPositiveNetEdge");
        var wSum = finalEval.ExpertWeights[0] + finalEval.ExpertWeights[1] + finalEval.ExpertWeights[2];
        check(Math.Abs(wSum - 1.0d) < 1e-12d, "Val3_Shadow_FtrlWeightsSumToOne");
        check(finalEval.ExpertWeights[0] > finalEval.ExpertWeights[2], "Val3_Shadow_FtrlPrefersAccurateExpertOverWrongExpert");
    }

    private static void CheckReplayIntegrationStatelessDeterminism(Action<bool, string> check)
    {
        // Stateless reconstruction determinism with C1 + C4 + CrossMarket + ShadowReplay all enabled.
        var cfg = new CleanSlateReplayConfig(
            Mode: OperationalCapitalMode.LiveOperational,
            InitialBalanceEur: 300m,
            Provenance: "VAL3_FULL_DETERMINISM",
            RequireMatureSignal: false,
            IncludeCausalSwapInSignalCostBps: true,
            UsePortfolioCandidateRanking: true,
            SignalMode: ExecutiveSignalMode.LegacyMhTsr, // explicit legacy MhTsrEngine opt-in (Track A PR-A2)
            CrossMarketConfig: new CrossMarketConfig { VolatilityEwmaBars = 10, CorrelationEwmaBars = 15, MinCorrelationObservations = 8 },
            ShadowReplayConfig: new ShadowReplayConfig { MaxPendingEpisodes = 64, MinMaturedEpisodes = 5 });

        var startMs = new DateTimeOffset(2025, 3, 3, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var bars = new List<CleanSlateReplayBar>();
        decimal eur = 1.1000m, gbp = 1.2500m;
        for (int i = 0; i < 40; i++)
        {
            var ts = startMs + i * HourMs;
            eur += (i % 4 == 0 ? -0.0005m : 0.0008m);
            gbp += (i % 4 == 0 ? -0.0006m : 0.0009m);
            bars.Add(new CleanSlateReplayBar(ts, "EURUSD", "FX", "FX_USD", "MH-TSR", eur, eur + 0.0002m, eur + 0.0010m, eur - 0.0008m, 0.90m, 1000m, 1000m, 100000m, 0.033m, 0.00003m, 0.00003m, 0.0001m, 0.005m, false, 1.5d, eur, SwapPerDayPerUnitEur: 0.00005m));
            bars.Add(new CleanSlateReplayBar(ts, "GBPUSD", "FX", "FX_GBP", "MH-TSR", gbp, gbp + 0.0002m, gbp + 0.0010m, gbp - 0.0008m, 0.90m, 1000m, 1000m, 100000m, 0.033m, 0.00003m, 0.00003m, 0.0001m, 0.005m, false, 1.5d, gbp, SwapPerDayPerUnitEur: 0.00005m));
        }

        // Candidate override produces opposing directions on same symbol on step 20 to verify C4 enforcement in replay
        Func<CleanSlateReplayBar, MhTsrSignal?, CleanSlateCandidate?> factory = (bar, _) =>
            new CleanSlateCandidate(
                bar.Symbol, bar.Factor, bar.Family, 1, bar.Ask, 0.0050m, bar.AdverseSlippagePrice,
                bar.EurPerUnitPerPrice, bar.GapFractionQ99, bar.CanCrossClose,
                bar.EntryCostPerUnitEur, bar.CloseCostPerUnitEur,
                0.0040m, 0.0005m, 0.0030m, bar.MarginPerUnitEur,
                bar.MinVolumeUnits, bar.VolumeStepUnits, bar.MaxVolumeUnits, 1.5d, bar.ObservedMarketPrice);

        var r1 = CleanSlateReplayRunner.Run(cfg, bars, candidateOverride: factory);
        var r2 = CleanSlateReplayRunner.Run(cfg, bars, candidateOverride: factory);

        check(r1.DeterministicDigestSha256 == r2.DeterministicDigestSha256, "Val3_Replay_StatelessRestartBitExactDigest");
        check(r1.MaxDrawdownFraction < 0.30m, "Val3_Replay_ContinuousDdStrictlyBelow30Pct");
    }

    private static void CheckAuditR1RegressionsM1ThroughM4(Action<bool, string> check)
    {
        // M31-M1 (Witness W5a): UsePortfolioCandidateRanking=true must deduplicate (Symbol, Horizon)
        // on consecutive same-direction bars (OpenPositionCount == 1, NOT 3).
        {
            var cfgRanked = new CleanSlateReplayConfig(
                Mode: OperationalCapitalMode.LiveOperational,
                InitialBalanceEur: 300m,
                Provenance: "M31_M1_W5A",
                RequireMatureSignal: false,
                UsePortfolioCandidateRanking: true,
                SignalMode: ExecutiveSignalMode.LegacyMhTsr); // explicit legacy MhTsrEngine opt-in (Track A PR-A2)
            var startMs = new DateTimeOffset(2025, 4, 7, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            var session = new CleanSlateCoreSession(cfgRanked, candidateOverride: (bar, _) =>
                new CleanSlateCandidate(
                    bar.Symbol, bar.Factor, bar.Family, 1, bar.Ask, 0.0050m, bar.AdverseSlippagePrice,
                    bar.EurPerUnitPerPrice, bar.GapFractionQ99, bar.CanCrossClose,
                    bar.EntryCostPerUnitEur, bar.CloseCostPerUnitEur,
                    0.0040m, 0.0005m, 0.0030m, bar.MarginPerUnitEur,
                    bar.MinVolumeUnits, bar.VolumeStepUnits, bar.MaxVolumeUnits, 1.5d, bar.ObservedMarketPrice));

            for (int i = 0; i < 3; i++)
            {
                var ts = startMs + i * HourMs;
                var b = new CleanSlateReplayBar(ts, "EURUSD", "FX", "FX_USD", "MH-TSR", 1.1000m, 1.1002m, 1.1010m, 1.0990m, 0.90m, 1000m, 1000m, 100000m, 0.033m, 0.00003m, 0.00003m, 0.0001m, 0.005m, false, 1.5d, 1.1001m);
                session.StepTimestamp(ts, new[] { b });
            }
            var res = session.BuildResult();
            check(session.OpenPositionCount == 1, "Val3_R1_M31M1_W5a_DeduplicatesSameSymbolHorizon");
            check(res.Decisions.Count(d => d.Reason == "SKIP_ALREADY_OPEN_SYMBOL_HORIZON") == 2, "Val3_R1_M31M1_W5a_LogsSkipAlreadyOpenTwice");
        }

        // M31-M2: ShadowReplay horizon-scaled swap (1h vs 120h) + non-zero RealizedSlippageBps from AdverseSlippagePrice.
        {
            var shCfg = new ShadowReplayConfig { MaxPendingEpisodes = 32, FeatureDimension = 2, NumExperts = 2, MinMaturedEpisodes = 1 };
            var sh = new ShadowCounterfactualReplay(shCfg);
            sh.EnqueueEpisode(new ShadowEpisodeCandidate("EURUSD", 1, 1, 1.0000m, 2.0d, new[] { 1d, 0d }, new[] { 5d, 0d }, CreatedBarIndex: 1, MaturityBarIndex: 2));
            sh.EnqueueEpisode(new ShadowEpisodeCandidate("EURUSD", 1, 120, 1.0000m, 2.0d, new[] { 1d, 0d }, new[] { 5d, 0d }, CreatedBarIndex: 1, MaturityBarIndex: 121));

            var m1h = sh.OnBarClosed(2, new Dictionary<string, ShadowClosedQuote>
            {
                ["EURUSD"] = new ShadowClosedQuote("EURUSD", 1.0100m, RealizedSpreadBps: 1.0d, RealizedCommissionBps: 0.5d, RealizedSwapBps: 0d, RealizedSlippageBps: 1.5d, RealizedSwapBpsPerDay: 24.0d)
            });
            var m120h = sh.OnBarClosed(121, new Dictionary<string, ShadowClosedQuote>
            {
                ["EURUSD"] = new ShadowClosedQuote("EURUSD", 1.0100m, RealizedSpreadBps: 1.0d, RealizedCommissionBps: 0.5d, RealizedSwapBps: 0d, RealizedSlippageBps: 1.5d, RealizedSwapBpsPerDay: 24.0d)
            });
            check(m1h.Count == 1 && m120h.Count == 1, "Val3_R1_M31M2_BothHorizonsMature");
            // 1h: spread(1) + comm(0.5) + swap(24 * 1/24 = 1) + 2*slip(3) = 5.5 bps
            // 120h: spread(1) + comm(0.5) + swap(24 * 120/24 = 120) + 2*slip(3) = 124.5 bps
            check(Math.Abs(m1h[0].TotalRealizedCostBps - 5.5d) < 1e-9d, "Val3_R1_M31M2_1hSwapAndSlippageExact");
            check(Math.Abs(m120h[0].TotalRealizedCostBps - 124.5d) < 1e-9d, "Val3_R1_M31M2_120hSwapScales5DaysExact");

            // End-to-end replay runner populates non-zero slippage from bar.AdverseSlippagePrice
            var cfgSh = new CleanSlateReplayConfig(
                Mode: OperationalCapitalMode.LiveOperational,
                InitialBalanceEur: 300m,
                Provenance: "M31_M2_REPLAY",
                ShadowReplayConfig: new ShadowReplayConfig { MaxPendingEpisodes = 32, MinMaturedEpisodes = 1 });
            var sessSh = new CleanSlateCoreSession(cfgSh, candidateOverride: (bar, _) =>
                new CleanSlateCandidate(
                    bar.Symbol, bar.Factor, bar.Family, 1, bar.Ask, 0.0050m, bar.AdverseSlippagePrice,
                    bar.EurPerUnitPerPrice, bar.GapFractionQ99, bar.CanCrossClose,
                    bar.EntryCostPerUnitEur, bar.CloseCostPerUnitEur,
                    0.0040m, 0.0005m, 0.0030m, bar.MarginPerUnitEur,
                    bar.MinVolumeUnits, bar.VolumeStepUnits, bar.MaxVolumeUnits, 1.5d, bar.ObservedMarketPrice));
            var t0 = new DateTimeOffset(2025, 4, 7, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            for (int i = 0; i < 6; i++)
            {
                var b = new CleanSlateReplayBar(t0 + i * HourMs, "EURUSD", "FX", "FX_USD", "MH-TSR", 1.1000m, 1.1002m, 1.1010m, 1.0990m, 0.90m, 1000m, 1000m, 100000m, 0.033m, 0.00003m, 0.00003m, 0.0005m, 0.005m, false, 1.5d, 1.1001m, SwapPerDayPerUnitEur: 0.0001m);
                sessSh.StepTimestamp(t0 + i * HourMs, new[] { b });
            }
            check(sessSh.ShadowReplay is not null && sessSh.ShadowReplay.MaturedCount >= 1 && sessSh.ShadowReplay.AreWeightsFinite(), "Val3_R1_M31M2_ReplayShadowMaturesCleanly");
        }

        // M31-m1 (Witness W1b): Non-finite swap rates must fail-closed (never 0d).
        {
            var tue20Utc = new DateTimeOffset(2025, 1, 7, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            var nanProf = new CausalFinancingProfile(double.NaN, -1d);
            var negInfProf = new CausalFinancingProfile(double.NegativeInfinity, -1d);
            var posInfProf = new CausalFinancingProfile(double.PositiveInfinity, -1d);

            check(double.IsPositiveInfinity(CausalFinancingCostEstimator.EstimateAdverseSwapBps(1, 4, tue20Utc, nanProf)), "Val3_R1_M31m1_W1b_NaNFailsClosedToPosInf");
            check(double.IsPositiveInfinity(CausalFinancingCostEstimator.EstimateAdverseSwapBps(1, 4, tue20Utc, negInfProf)), "Val3_R1_M31m1_W1b_NegInfFailsClosedToPosInf");
            check(double.IsPositiveInfinity(CausalFinancingCostEstimator.EstimateAdverseSwapBps(1, 4, tue20Utc, posInfProf)), "Val3_R1_M31m1_W1b_PosInfFailsClosedToPosInf");
            check(double.IsNaN(CausalFinancingCostEstimator.EstimateSignedSwapBps(1, 4, tue20Utc, nanProf)), "Val3_R1_M31m1_W1b_SignedNaNReturnsNaN");

            // MhTsrEngine must emit NO signal (fail-closed) when given a non-finite swap rate.
            var eng = new MhTsrEngine(new MhTsrConfig { Horizons = new[] { 4 }, LowerBoundZ = 1.0d });
            var startMs = new DateTimeOffset(2025, 1, 6, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            decimal p = 100m;
            for (int i = 0; i < 200; i++)
            {
                p += (i % 4 == 0 ? 0.05m : 0.10m);
                var sigs = eng.OnTimestampClosed(startMs + i * HourMs, new[] { new MhTsrSymbolBar("EURUSD", "FX", new MhTsrBar(startMs + i * HourMs, p), 1d, i == 199 ? nanProf : null) });
                if (i == 199)
                    check(sigs.Count == 0, "Val3_R1_M31m1_W1b_MhTsrEmitsNoSignalOnNonFiniteSwap");
            }
        }

        // M31-m2 (Witness W3e): ShadowClosedQuote with NaN / Infinity / negative cost fails closed (matured == 0).
        {
            var sh = new ShadowCounterfactualReplay(new ShadowReplayConfig { MaxPendingEpisodes = 16, FeatureDimension = 2, NumExperts = 2, MinMaturedEpisodes = 1 });
            sh.EnqueueEpisode(new ShadowEpisodeCandidate("EURUSD", 1, 4, 1.0000m, 2.0d, new[] { 1d, 0d }, new[] { 10d, 0d }, 1, 5));
            var mNan = sh.OnBarClosed(5, new Dictionary<string, ShadowClosedQuote>
            {
                ["EURUSD"] = new ShadowClosedQuote("EURUSD", 1.0100m, RealizedSpreadBps: double.NaN, RealizedCommissionBps: 0.5d, RealizedSwapBps: 1.0d, RealizedSlippageBps: 0d)
            });
            check(mNan.Count == 0 && sh.MaturedCount == 0, "Val3_R1_M31m2_W3e_NanSpreadRejectsFailClosed");

            sh.EnqueueEpisode(new ShadowEpisodeCandidate("EURUSD", 1, 4, 1.0000m, 2.0d, new[] { 1d, 0d }, new[] { 10d, 0d }, 6, 10));
            var mNeg = sh.OnBarClosed(10, new Dictionary<string, ShadowClosedQuote>
            {
                ["EURUSD"] = new ShadowClosedQuote("EURUSD", 1.0100m, RealizedSpreadBps: 1.0d, RealizedCommissionBps: -0.5d, RealizedSwapBps: 1.0d, RealizedSlippageBps: 0d)
            });
            check(mNeg.Count == 0 && sh.MaturedCount == 0 && sh.AreWeightsFinite(), "Val3_R1_M31m2_W3e_NegativeCostRejectsFailClosed");
        }

        // M31-m3: Exact rollover timestamp alignment via DecisionCloseTimeUtcMs (zero +1h shift).
        {
            // Tuesday 20:00 UTC -> 1h horizon (20:00, 21:00] crosses 21:00 rollover (1 day).
            // Tuesday 21:00 UTC -> 1h horizon (21:00, 22:00] does NOT cross 21:00 rollover (0 days).
            var tue20Utc = new DateTimeOffset(2025, 1, 7, 20, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            var tue21Utc = tue20Utc + HourMs;
            check(CausalFinancingCostEstimator.CountEffectiveSwapDays(tue20Utc, 1, DayOfWeek.Wednesday, 21) == 1, "Val3_R1_M31m3_20UtcCrosses21Rollover");
            check(CausalFinancingCostEstimator.CountEffectiveSwapDays(tue21Utc, 1, DayOfWeek.Wednesday, 21) == 0, "Val3_R1_M31m3_21UtcDoesNotCross21Rollover");

            // Verify MhTsrEngine honors DecisionCloseTimeUtcMs == tue20Utc when openTimeUnixMs == tue20Utc (CleanSlateReplayRunner convention)
            var eng = new MhTsrEngine(new MhTsrConfig { Horizons = new[] { 1 }, LowerBoundZ = 1.0d });
            decimal p = 100m;
            for (int i = 0; i < 160; i++)
            {
                var ts = tue20Utc - (159 - i) * HourMs;
                p += (i % 3 == 0 ? 0.05m : 0.10m);
                CausalFinancingProfile? fin = i == 159
                    ? new CausalFinancingProfile(-10d, -10d, DayOfWeek.Wednesday, 21, UseProrataFloorWhenNoRollover: false, DecisionCloseTimeUtcMs: ts)
                    : null;
                var sigs = eng.OnTimestampClosed(ts, new[] { new MhTsrSymbolBar("EURUSD", "FX", new MhTsrBar(ts, p), 1d, fin) });
                if (i == 159 && sigs.Count == 1 && sigs[0].Direction != 0)
                {
                    // Must charge 10 bps swap (1 day at 21:00 UTC) -> total CostBps == 11.0 (NOT 1.0 from +1h shift to 21:00!)
                    check(Math.Abs(sigs[0].CostBps - 11.0d) < 1e-9d, "Val3_R1_M31m3_ExactCloseTimeAlignmentNoPlus1hShift");
                }
            }
        }
    }
}
