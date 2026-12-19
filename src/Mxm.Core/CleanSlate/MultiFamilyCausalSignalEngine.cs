// MXM Val 6 SEM-M6 (Part 2) — Multi-Family & Multi-Timeframe Causal Signal Engine.
//
// Design contract:
//  * Pure C# .NET 10 computation: zero LocalStorage, zero I/O, zero DateTime.Now/UtcNow,
//    zero Random, zero Math.Exp/Log/Pow (uses only + - * / and Math.Sqrt).
//  * Strictly causal: operates exclusively on closed bars with CloseTimeUtcMs <= decisionTimeUtcMs
//    produced via CausalMultiTimeframeAggregator.
//  * Orthogonal signal families:
//      1. MH_TSR                   — Multi-Horizon Time-Series Return (trend/momentum persistence).
//      2. MEAN_REVERSION_VOL_BAND  — Causal volatility-band mean reversion with anti-falling-knife guard.
//      3. BREAKOUT_VOL_COMPRESSION — Volatility squeeze breakout against strictly prior [t-N..t-1] channel.
//  * Integrates causal adverse financing via CausalFinancingCostEstimator and plugs directly into
//    PortfolioCandidateRanker via ToPortfolioCandidateInput / RankWithPortfolioRanker.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record MultiFamilySignalCandidate(
    string Symbol,
    string FamilyId,
    CausalTimeframe Timeframe,
    int Direction,
    double RawStrength,
    double ExpectedGrossEdgeBps,
    double EstimatedCostBps,
    double ExpectedNetEdgeBps,
    double EstimatedVolatilityBps,
    double SuggestedStopDistanceFraction,
    int SuggestedHorizonBars,
    int SuggestedHorizonHours,
    double Confidence,
    long DecisionTimeUtcMs)
{
    public PortfolioCandidateInput ToPortfolioCandidateInput(
        double notionalEur = 100d,
        double stopRiskMultiple = 1.0d)
    {
        if (!double.IsFinite(notionalEur) || notionalEur <= 0d ||
            !double.IsFinite(stopRiskMultiple) || stopRiskMultiple <= 0d)
        {
            return new PortfolioCandidateInput(Symbol, SuggestedHorizonHours, 0, 0d, 0d, 0d);
        }

        var expectedNetEur = notionalEur * (ExpectedNetEdgeBps / 10_000d);
        var standaloneWclEur = notionalEur * SuggestedStopDistanceFraction * stopRiskMultiple;
        var denom = EstimatedVolatilityBps > 1e-6d ? EstimatedVolatilityBps : 1e-6d;
        var scoreLowerBound = ExpectedNetEdgeBps / denom;

        return new PortfolioCandidateInput(
            Symbol: Symbol,
            HorizonHours: SuggestedHorizonHours,
            Direction: Direction,
            ExpectedNetEur: expectedNetEur,
            StandaloneWclEur: standaloneWclEur,
            ScoreLowerBound: scoreLowerBound);
    }
}

public sealed record MultiFamilySymbolSeries(
    string Symbol,
    string AssetClass,
    CausalTimeframe SourceTimeframe,
    IReadOnlyList<CausalOhlcvBar> SourceBars,
    double RoundTripSpreadAndCommissionBps,
    CausalFinancingProfile? Financing = null);

public sealed record MultiFamilySignalConfig
{
    public IReadOnlyList<CausalTimeframe> Timeframes { get; init; } =
        new[] { CausalTimeframe.M15, CausalTimeframe.M30, CausalTimeframe.H1, CausalTimeframe.H4 };

    public bool EnableMhTsr { get; init; } = true;
    public bool EnableMeanReversionVolBand { get; init; } = true;
    public bool EnableBreakoutVolCompression { get; init; } = true;
    public double MinCoverageFraction { get; init; } = 1.0d;

    // Family 1: MH_TSR
    public int MhTsrFastLookback { get; init; } = 4;
    public int MhTsrSlowLookback { get; init; } = 16;
    public int MhTsrVolLookback { get; init; } = 20;
    public double MhTsrMinStrength { get; init; } = 0.55d;
    public int MhTsrHorizonBars { get; init; } = 6;

    // Family 2: MEAN_REVERSION_VOL_BAND
    public int MeanRevLookback { get; init; } = 20;
    public double MeanRevEntryZScore { get; init; } = 1.75d;
    public double MeanRevMaxExplosiveVolRatio { get; init; } = 2.25d;
    public int MeanRevHorizonBars { get; init; } = 4;

    // Family 3: BREAKOUT_VOL_COMPRESSION
    public int BreakoutShortAtrBars { get; init; } = 6;
    public int BreakoutLongAtrBars { get; init; } = 24;
    public int BreakoutChannelBars { get; init; } = 12;
    public double BreakoutCompressionThreshold { get; init; } = 0.78d;
    public int BreakoutHorizonBars { get; init; } = 8;

    // Risk & Cost filtering (Val 7 XIX-A structural unit-economics hurdle)
    public double StopVolatilityMultiple { get; init; } = 2.5d;
    public double MinStopDistanceFraction { get; init; } = 0.0015d;
    public double MaxStopDistanceFraction { get; init; } = 0.15d;
    public double MinNetEdgeBps { get; init; } = 2.0d;
    public double MinGrossToFrictionMultiple { get; init; } = 2.25d;
    public double UncertaintyHaircutBps { get; init; } = 1.5d;

    // Conservative causal edge calibration scales (prevent systematic gross edge over-estimation vs realized friction)
    public double MhTsrGrossEdgeScale { get; init; } = 0.14d;
    public double MeanRevGrossEdgeScale { get; init; } = 0.18d;
    public double BreakoutGrossEdgeBaseScale { get; init; } = 0.25d;
    public double BreakoutGrossEdgeMagScale { get; init; } = 0.12d;
}

public sealed record MultiFamilyUniverseEvaluationResult(
    long DecisionTimeUtcMs,
    IReadOnlyList<MultiFamilySignalCandidate> Candidates,
    int TotalRawSignals,
    int AdmittedNetPositiveSignals,
    int RejectedCostFilteredSignals,
    IReadOnlyDictionary<string, int> CountsByFamily,
    IReadOnlyDictionary<string, int> CountsByTimeframe,
    int ActiveFamilyCount,
    double FamilyHerfindahlIndex,
    double EffectiveFamilyCount,
    double FamilySignAgreementRate);

public static class MultiFamilyCausalSignalEngine
{
    public const string FamilyMhTsr = "MH_TSR";
    public const string FamilyMeanReversionVolBand = "MEAN_REVERSION_VOL_BAND";
    public const string FamilyBreakoutVolCompression = "BREAKOUT_VOL_COMPRESSION";

    /// <summary>
    /// R1-M3 (W8): Strict fail-closed validation of MultiFamilySignalConfig so invalid lookbacks,
    /// inverted windows, or non-finite/negative thresholds never throw ArgumentOutOfRangeException.
    /// </summary>
    public static bool IsValidConfig(MultiFamilySignalConfig? config)
    {
        if (config is null) return false;
        if (config.Timeframes is null || config.Timeframes.Count == 0) return false;
        for (var i = 0; i < config.Timeframes.Count; i++)
        {
            if ((int)config.Timeframes[i] <= 0) return false;
        }

        if (!double.IsFinite(config.MinCoverageFraction) || config.MinCoverageFraction <= 0d || config.MinCoverageFraction > 1.0d)
            return false;

        // Family 1: MH_TSR
        if (config.MhTsrFastLookback < 1 || config.MhTsrSlowLookback <= config.MhTsrFastLookback || config.MhTsrVolLookback < 2)
            return false;
        if (!double.IsFinite(config.MhTsrMinStrength) || config.MhTsrMinStrength < 0d)
            return false;
        if (config.MhTsrHorizonBars < 1)
            return false;

        // Family 2: MEAN_REVERSION_VOL_BAND
        if (config.MeanRevLookback < 3)
            return false;
        if (!double.IsFinite(config.MeanRevEntryZScore) || config.MeanRevEntryZScore <= 0d)
            return false;
        if (!double.IsFinite(config.MeanRevMaxExplosiveVolRatio) || config.MeanRevMaxExplosiveVolRatio <= 0d)
            return false;
        if (config.MeanRevHorizonBars < 1)
            return false;

        // Family 3: BREAKOUT_VOL_COMPRESSION
        if (config.BreakoutShortAtrBars < 1 || config.BreakoutLongAtrBars <= config.BreakoutShortAtrBars || config.BreakoutChannelBars < 2)
            return false;
        if (!double.IsFinite(config.BreakoutCompressionThreshold) || config.BreakoutCompressionThreshold <= 0d)
            return false;
        if (config.BreakoutHorizonBars < 1)
            return false;

        // Risk & Cost filtering
        if (!double.IsFinite(config.StopVolatilityMultiple) || config.StopVolatilityMultiple <= 0d)
            return false;
        if (!double.IsFinite(config.MinStopDistanceFraction) || config.MinStopDistanceFraction <= 0d || config.MinStopDistanceFraction >= 1.0d)
            return false;
        if (!double.IsFinite(config.MaxStopDistanceFraction) || config.MaxStopDistanceFraction < config.MinStopDistanceFraction || config.MaxStopDistanceFraction >= 1.0d)
            return false;
        if (!double.IsFinite(config.MinNetEdgeBps) || config.MinNetEdgeBps < 0d)
            return false;
        if (!double.IsFinite(config.MinGrossToFrictionMultiple) || config.MinGrossToFrictionMultiple < 1.0d)
            return false;
        if (!double.IsFinite(config.UncertaintyHaircutBps) || config.UncertaintyHaircutBps < 0d)
            return false;
        if (!double.IsFinite(config.MhTsrGrossEdgeScale) || config.MhTsrGrossEdgeScale <= 0d)
            return false;
        if (!double.IsFinite(config.MeanRevGrossEdgeScale) || config.MeanRevGrossEdgeScale <= 0d)
            return false;
        if (!double.IsFinite(config.BreakoutGrossEdgeBaseScale) || config.BreakoutGrossEdgeBaseScale <= 0d)
            return false;
        if (!double.IsFinite(config.BreakoutGrossEdgeMagScale) || config.BreakoutGrossEdgeMagScale < 0d)
            return false;

        return true;
    }

    /// <summary>
    /// Val 7 XIX-A unit-economics hurdle: a signal is economically admissible only if its expected gross edge
    /// covers at least MinGrossToFrictionMultiple * EstimatedCostBps + UncertaintyHaircutBps AND leaves at least
    /// MinNetEdgeBps after full causal round-trip friction (spread + commission + slippage + adverse swap).
    /// </summary>
    public static bool PassesUnitEconomicsHurdle(MultiFamilySignalCandidate? cand, MultiFamilySignalConfig? config = null)
    {
        if (cand is null) return false;
        var cfg = config ?? new MultiFamilySignalConfig();
        if (!IsValidConfig(cfg)) return false;
        // Val 8 R1-m1: fail-closed on non-positive gross edge OR inconsistent net > gross - cost.
        if (!double.IsFinite(cand.ExpectedGrossEdgeBps) ||
            !double.IsFinite(cand.EstimatedCostBps) ||
            !double.IsFinite(cand.ExpectedNetEdgeBps) ||
            cand.ExpectedGrossEdgeBps <= 0d ||
            cand.EstimatedCostBps < 0d ||
            cand.ExpectedNetEdgeBps > cand.ExpectedGrossEdgeBps - cand.EstimatedCostBps + 1e-9d)
            return false;

        var requiredGrossBps = cfg.MinGrossToFrictionMultiple * cand.EstimatedCostBps + cfg.UncertaintyHaircutBps;
        return cand.ExpectedGrossEdgeBps >= requiredGrossBps &&
               cand.ExpectedNetEdgeBps >= cfg.MinNetEdgeBps;
    }

    /// <summary>
    /// Evaluates all enabled causal families on a single (Symbol, Timeframe) series of strictly closed bars.
    /// Any bar with CloseTimeUtcMs > decisionTimeUtcMs is filtered out defensively even if caller passed raw bars.
    /// </summary>
    public static IReadOnlyList<MultiFamilySignalCandidate> EvaluateSeries(
        string symbol,
        CausalTimeframe timeframe,
        IReadOnlyList<CausalOhlcvBar>? closedBars,
        long decisionTimeUtcMs,
        double roundTripSpreadAndCommissionBps,
        CausalFinancingProfile? financing = null,
        MultiFamilySignalConfig? config = null)
    {
        if (string.IsNullOrWhiteSpace(symbol) || closedBars is null || closedBars.Count == 0)
            return Array.Empty<MultiFamilySignalCandidate>();
        if (!double.IsFinite(roundTripSpreadAndCommissionBps) || roundTripSpreadAndCommissionBps < 0d)
            return Array.Empty<MultiFamilySignalCandidate>();

        var cfg = config ?? new MultiFamilySignalConfig();
        if ((int)timeframe <= 0 || !IsValidConfig(cfg))
            return Array.Empty<MultiFamilySignalCandidate>();

        // Defensive anti-lookahead slice: keep only OHLC-consistent bars with CloseTimeUtcMs <= decisionTimeUtcMs.
        var causalBars = new List<CausalOhlcvBar>(closedBars.Count);
        for (var i = 0; i < closedBars.Count; i++)
        {
            var b = closedBars[i];
            if (b.CloseTimeUtcMs <= decisionTimeUtcMs &&
                b.CloseTimeUtcMs > b.OpenTimeUtcMs &&
                b.Open > 0m && b.High > 0m && b.Low > 0m && b.Close > 0m &&
                b.High >= b.Low &&
                b.High >= Math.Max(b.Open, b.Close) &&
                b.Low <= Math.Min(b.Open, b.Close) &&
                b.Volume >= 0m)
            {
                causalBars.Add(b);
            }
        }

        if (causalBars.Count < 8)
            return Array.Empty<MultiFamilySignalCandidate>();

        causalBars.Sort((a, b) => a.OpenTimeUtcMs.CompareTo(b.OpenTimeUtcMs));

        var raw = new List<MultiFamilySignalCandidate>(3);

        if (cfg.EnableMhTsr)
        {
            var sig = EvaluateMhTsr(symbol, timeframe, causalBars, decisionTimeUtcMs, roundTripSpreadAndCommissionBps, financing, cfg);
            if (sig is not null) raw.Add(sig);
        }

        if (cfg.EnableMeanReversionVolBand)
        {
            var sig = EvaluateMeanReversionVolBand(symbol, timeframe, causalBars, decisionTimeUtcMs, roundTripSpreadAndCommissionBps, financing, cfg);
            if (sig is not null) raw.Add(sig);
        }

        if (cfg.EnableBreakoutVolCompression)
        {
            var sig = EvaluateBreakoutVolCompression(symbol, timeframe, causalBars, decisionTimeUtcMs, roundTripSpreadAndCommissionBps, financing, cfg);
            if (sig is not null) raw.Add(sig);
        }

        return raw;
    }

    /// <summary>
    /// Evaluates the full universe across all configured (Symbol, Timeframe, Family) tuples,
    /// filters by net positive edge after causal spread/commission/financing costs, and computes
    /// family diversity/orthogonality telemetry.
    /// </summary>
    public static MultiFamilyUniverseEvaluationResult EvaluateUniverseCandidates(
        IReadOnlyList<MultiFamilySymbolSeries>? universe,
        long decisionTimeUtcMs,
        MultiFamilySignalConfig? config = null)
    {
        var cfg = config ?? new MultiFamilySignalConfig();
        var countsByFamily = new Dictionary<string, int>(StringComparer.Ordinal);
        var countsByTimeframe = new Dictionary<string, int>(StringComparer.Ordinal);

        if (universe is null || universe.Count == 0 || !IsValidConfig(cfg))
        {
            return new MultiFamilyUniverseEvaluationResult(
                DecisionTimeUtcMs: decisionTimeUtcMs,
                Candidates: Array.Empty<MultiFamilySignalCandidate>(),
                TotalRawSignals: 0,
                AdmittedNetPositiveSignals: 0,
                RejectedCostFilteredSignals: 0,
                CountsByFamily: countsByFamily,
                CountsByTimeframe: countsByTimeframe,
                ActiveFamilyCount: 0,
                FamilyHerfindahlIndex: 0d,
                EffectiveFamilyCount: 0d,
                FamilySignAgreementRate: 0d);
        }

        // Canonical symbol ordering for permutation invariance.
        var orderedUniverse = new List<MultiFamilySymbolSeries>(universe.Count);
        for (var i = 0; i < universe.Count; i++)
        {
            if (universe[i] is not null && !string.IsNullOrWhiteSpace(universe[i].Symbol))
                orderedUniverse.Add(universe[i]);
        }
        orderedUniverse.Sort((a, b) => string.CompareOrdinal(a.Symbol, b.Symbol));

        var orderedTimeframes = new List<CausalTimeframe>(cfg.Timeframes.Count);
        for (var i = 0; i < cfg.Timeframes.Count; i++)
        {
            if (!orderedTimeframes.Contains(cfg.Timeframes[i]))
                orderedTimeframes.Add(cfg.Timeframes[i]);
        }
        orderedTimeframes.Sort((a, b) => ((int)a).CompareTo((int)b));

        var admitted = new List<MultiFamilySignalCandidate>();
        var totalRaw = 0;
        var rejectedCost = 0;
        var overlapPairs = 0;
        var overlapAgreements = 0;

        for (var s = 0; s < orderedUniverse.Count; s++)
        {
            var series = orderedUniverse[s];
            for (var t = 0; t < orderedTimeframes.Count; t++)
            {
                var tf = orderedTimeframes[t];
                if ((int)tf < (int)series.SourceTimeframe || (int)tf % (int)series.SourceTimeframe != 0)
                    continue;

                var aggBars = CausalMultiTimeframeAggregator.Aggregate(
                    series.SourceBars,
                    series.SourceTimeframe,
                    tf,
                    decisionTimeUtcMs,
                    cfg.MinCoverageFraction);

                if (aggBars.Count < 8)
                    continue;

                var rawSignals = EvaluateSeries(
                    series.Symbol,
                    tf,
                    aggBars,
                    decisionTimeUtcMs,
                    series.RoundTripSpreadAndCommissionBps,
                    series.Financing,
                    cfg);

                // Measure pairwise sign agreement across distinct families on the same (Symbol, Timeframe).
                for (var i = 0; i < rawSignals.Count; i++)
                {
                    for (var j = i + 1; j < rawSignals.Count; j++)
                    {
                        overlapPairs++;
                        if (rawSignals[i].Direction == rawSignals[j].Direction)
                            overlapAgreements++;
                    }
                }

                for (var i = 0; i < rawSignals.Count; i++)
                {
                    var cand = rawSignals[i];
                    totalRaw++;
                    if (PassesUnitEconomicsHurdle(cand, cfg))
                    {
                        admitted.Add(cand);
                        countsByFamily[cand.FamilyId] = countsByFamily.TryGetValue(cand.FamilyId, out var fc) ? fc + 1 : 1;
                        var tfCode = cand.Timeframe.ToCode();
                        countsByTimeframe[tfCode] = countsByTimeframe.TryGetValue(tfCode, out var tc) ? tc + 1 : 1;
                    }
                    else
                    {
                        rejectedCost++;
                    }
                }
            }
        }

        // Deterministic sort: ExpectedNetEdgeBps desc, then Symbol Ordinal, Timeframe asc, FamilyId Ordinal, Direction asc.
        admitted.Sort((a, b) =>
        {
            var cmp = b.ExpectedNetEdgeBps.CompareTo(a.ExpectedNetEdgeBps);
            if (cmp != 0) return cmp;
            cmp = string.CompareOrdinal(a.Symbol, b.Symbol);
            if (cmp != 0) return cmp;
            cmp = ((int)a.Timeframe).CompareTo((int)b.Timeframe);
            if (cmp != 0) return cmp;
            cmp = string.CompareOrdinal(a.FamilyId, b.FamilyId);
            if (cmp != 0) return cmp;
            return a.Direction.CompareTo(b.Direction);
        });

        var hhi = 0d;
        if (admitted.Count > 0)
        {
            foreach (var kv in countsByFamily)
            {
                var share = (double)kv.Value / admitted.Count;
                hhi += share * share;
            }
        }
        var effectiveFamilies = hhi > 0d ? 1.0d / hhi : 0d;
        var signAgreement = overlapPairs > 0 ? (double)overlapAgreements / overlapPairs : 0d;

        return new MultiFamilyUniverseEvaluationResult(
            DecisionTimeUtcMs: decisionTimeUtcMs,
            Candidates: admitted,
            TotalRawSignals: totalRaw,
            AdmittedNetPositiveSignals: admitted.Count,
            RejectedCostFilteredSignals: rejectedCost,
            CountsByFamily: countsByFamily,
            CountsByTimeframe: countsByTimeframe,
            ActiveFamilyCount: countsByFamily.Count,
            FamilyHerfindahlIndex: hhi,
            EffectiveFamilyCount: effectiveFamilies,
            FamilySignAgreementRate: signAgreement);
    }

    /// <summary>
    /// Converts multi-family candidates directly into PortfolioCandidateRanker ranked candidates.
    /// </summary>
    public static IReadOnlyList<RankedPortfolioCandidate> RankWithPortfolioRanker(
        IReadOnlyList<MultiFamilySignalCandidate>? candidates,
        IReadOnlyList<PortfolioRiskExposure>? activeBook,
        Func<string, string, double>? getCorrelation = null,
        double defaultNotionalEur = 100d,
        double stopRiskMultiple = 1.0d)
    {
        if (candidates is null || candidates.Count == 0)
            return Array.Empty<RankedPortfolioCandidate>();

        var inputs = new List<PortfolioCandidateInput>(candidates.Count);
        for (var i = 0; i < candidates.Count; i++)
        {
            inputs.Add(candidates[i].ToPortfolioCandidateInput(defaultNotionalEur, stopRiskMultiple));
        }

        return PortfolioCandidateRanker.RankCandidates(inputs, activeBook ?? Array.Empty<PortfolioRiskExposure>(), getCorrelation);
    }

    private static MultiFamilySignalCandidate? EvaluateMhTsr(
        string symbol,
        CausalTimeframe tf,
        IReadOnlyList<CausalOhlcvBar> bars,
        long decisionTimeUtcMs,
        double spreadCommBps,
        CausalFinancingProfile? financing,
        MultiFamilySignalConfig cfg)
    {
        var minBars = Math.Max(cfg.MhTsrSlowLookback, cfg.MhTsrVolLookback) + 2;
        if (bars.Count < minBars) return null;

        var n = bars.Count;
        var sigma = ComputeReturnStdDev(bars, n - cfg.MhTsrVolLookback, n - 1);
        if (!double.IsFinite(sigma) || sigma <= 1e-6d) return null;

        var lastClose = (double)bars[n - 1].Close;
        var fastBase = (double)bars[n - 1 - cfg.MhTsrFastLookback].Close;
        var slowBase = (double)bars[n - 1 - cfg.MhTsrSlowLookback].Close;
        if (fastBase <= 0d || slowBase <= 0d) return null;

        var rFast = (lastClose - fastBase) / fastBase;
        var rSlow = (lastClose - slowBase) / slowBase;
        var zFast = rFast / (sigma * Math.Sqrt(cfg.MhTsrFastLookback));
        var zSlow = rSlow / (sigma * Math.Sqrt(cfg.MhTsrSlowLookback));

        if (!double.IsFinite(zFast) || !double.IsFinite(zSlow)) return null;
        if (zFast * zSlow <= 0d) return null; // require multi-horizon directional alignment

        var rawStrength = 0.5d * (Math.Abs(zFast) + Math.Abs(zSlow));
        if (rawStrength < cfg.MhTsrMinStrength) return null;

        var direction = zFast > 0d ? 1 : -1;
        var horizonHours = ComputeHorizonHours(tf, cfg.MhTsrHorizonBars);
        var grossEdgeBps = Math.Min(2.5d, rawStrength) * sigma * 10_000d * cfg.MhTsrGrossEdgeScale * Math.Sqrt(cfg.MhTsrHorizonBars);
        var totalCostBps = ComputeTotalCostBps(spreadCommBps, financing, direction, horizonHours, decisionTimeUtcMs);
        var netEdgeBps = grossEdgeBps - totalCostBps;
        var sigmaStopFrac = cfg.StopVolatilityMultiple * sigma * Math.Sqrt(cfg.MhTsrHorizonBars);
        var stopFrac = ComputeRealizedTailCalibratedStopFraction(bars, cfg.MhTsrSlowLookback, sigmaStopFrac, cfg.MinStopDistanceFraction, cfg.MaxStopDistanceFraction);
        var confidence = Clamp(rawStrength / (rawStrength + 1.5d), 0.05d, 1.0d);

        return new MultiFamilySignalCandidate(
            Symbol: symbol,
            FamilyId: FamilyMhTsr,
            Timeframe: tf,
            Direction: direction,
            RawStrength: rawStrength,
            ExpectedGrossEdgeBps: grossEdgeBps,
            EstimatedCostBps: totalCostBps,
            ExpectedNetEdgeBps: netEdgeBps,
            EstimatedVolatilityBps: sigma * 10_000d,
            SuggestedStopDistanceFraction: stopFrac,
            SuggestedHorizonBars: cfg.MhTsrHorizonBars,
            SuggestedHorizonHours: horizonHours,
            Confidence: confidence,
            DecisionTimeUtcMs: decisionTimeUtcMs);
    }

    private static MultiFamilySignalCandidate? EvaluateMeanReversionVolBand(
        string symbol,
        CausalTimeframe tf,
        IReadOnlyList<CausalOhlcvBar> bars,
        long decisionTimeUtcMs,
        double spreadCommBps,
        CausalFinancingProfile? financing,
        MultiFamilySignalConfig cfg)
    {
        var minBars = cfg.MeanRevLookback + 2;
        if (bars.Count < minBars) return null;

        var n = bars.Count;
        // Reference band strictly on prior [n - 1 - L .. n - 2] so the current bar extreme doesn't dilute its own band.
        var startIdx = n - 1 - cfg.MeanRevLookback;
        var endIdx = n - 2;

        var sum = 0d;
        for (var i = startIdx; i <= endIdx; i++)
            sum += (double)bars[i].Close;
        var mean = sum / cfg.MeanRevLookback;

        var varSum = 0d;
        for (var i = startIdx; i <= endIdx; i++)
        {
            var diff = (double)bars[i].Close - mean;
            varSum += diff * diff;
        }
        var std = Math.Sqrt(varSum / cfg.MeanRevLookback);
        if (!double.IsFinite(std) || std <= 1e-8d) return null;

        var lastClose = (double)bars[n - 1].Close;
        var z = (lastClose - mean) / std;
        if (!double.IsFinite(z) || Math.Abs(z) < cfg.MeanRevEntryZScore) return null;

        // Anti-falling-knife regime guard: reject if short-term true range exploded vs baseline true range.
        var longTr = ComputeAverageTrueRange(bars, startIdx, endIdx);
        var shortStart = Math.Max(startIdx, n - 3);
        var shortTr = ComputeAverageTrueRange(bars, shortStart, n - 1);
        if (longTr > 0d && (shortTr / longTr) > cfg.MeanRevMaxExplosiveVolRatio)
            return null;

        var direction = z > 0d ? -1 : 1; // fade extreme deviation back toward band center
        var sigma = ComputeReturnStdDev(bars, startIdx, endIdx);
        if (!double.IsFinite(sigma) || sigma <= 1e-6d) sigma = std / lastClose;

        var absZ = Math.Abs(z);
        var horizonHours = ComputeHorizonHours(tf, cfg.MeanRevHorizonBars);
        var grossEdgeBps = Math.Min(3.0d, absZ - 0.5d) * (std / lastClose) * 10_000d * cfg.MeanRevGrossEdgeScale;
        var totalCostBps = ComputeTotalCostBps(spreadCommBps, financing, direction, horizonHours, decisionTimeUtcMs);
        var netEdgeBps = grossEdgeBps - totalCostBps;
        var sigmaStopFrac = cfg.StopVolatilityMultiple * sigma * Math.Sqrt(cfg.MeanRevHorizonBars);
        var stopFrac = ComputeRealizedTailCalibratedStopFraction(bars, cfg.MeanRevLookback, sigmaStopFrac, cfg.MinStopDistanceFraction, cfg.MaxStopDistanceFraction);
        var confidence = Clamp((absZ - cfg.MeanRevEntryZScore + 0.5d) / (absZ + 1.0d), 0.10d, 1.0d);

        return new MultiFamilySignalCandidate(
            Symbol: symbol,
            FamilyId: FamilyMeanReversionVolBand,
            Timeframe: tf,
            Direction: direction,
            RawStrength: absZ,
            ExpectedGrossEdgeBps: grossEdgeBps,
            EstimatedCostBps: totalCostBps,
            ExpectedNetEdgeBps: netEdgeBps,
            EstimatedVolatilityBps: sigma * 10_000d,
            SuggestedStopDistanceFraction: stopFrac,
            SuggestedHorizonBars: cfg.MeanRevHorizonBars,
            SuggestedHorizonHours: horizonHours,
            Confidence: confidence,
            DecisionTimeUtcMs: decisionTimeUtcMs);
    }

    private static MultiFamilySignalCandidate? EvaluateBreakoutVolCompression(
        string symbol,
        CausalTimeframe tf,
        IReadOnlyList<CausalOhlcvBar> bars,
        long decisionTimeUtcMs,
        double spreadCommBps,
        CausalFinancingProfile? financing,
        MultiFamilySignalConfig cfg)
    {
        var minBars = Math.Max(cfg.BreakoutLongAtrBars, cfg.BreakoutChannelBars) + 2;
        if (bars.Count < minBars) return null;

        var n = bars.Count;
        var priorEnd = n - 2;
        var longAtrStart = n - 1 - cfg.BreakoutLongAtrBars;
        var shortAtrStart = n - 1 - cfg.BreakoutShortAtrBars;
        var channelStart = n - 1 - cfg.BreakoutChannelBars;

        var longAtr = ComputeAverageTrueRange(bars, longAtrStart, priorEnd);
        var shortAtr = ComputeAverageTrueRange(bars, shortAtrStart, priorEnd);
        if (!double.IsFinite(longAtr) || longAtr <= 1e-8d || !double.IsFinite(shortAtr) || shortAtr <= 0d)
            return null;

        var compressionRatio = shortAtr / longAtr;
        if (compressionRatio > cfg.BreakoutCompressionThreshold)
            return null;

        // Strictly prior Donchian channel over [t-N .. t-1] (zero look-ahead).
        var priorHigh = double.NegativeInfinity;
        var priorLow = double.PositiveInfinity;
        for (var i = channelStart; i <= priorEnd; i++)
        {
            var h = (double)bars[i].High;
            var l = (double)bars[i].Low;
            if (h > priorHigh) priorHigh = h;
            if (l < priorLow) priorLow = l;
        }

        var lastClose = (double)bars[n - 1].Close;
        int direction;
        double breakoutMag;
        if (lastClose > priorHigh)
        {
            direction = 1;
            breakoutMag = (lastClose - priorHigh) / longAtr;
        }
        else if (lastClose < priorLow)
        {
            direction = -1;
            breakoutMag = (priorLow - lastClose) / longAtr;
        }
        else
        {
            return null;
        }

        if (!double.IsFinite(breakoutMag) || breakoutMag <= 0d) return null;

        var cappedMag = Math.Min(2.0d, breakoutMag);
        var rawStrength = (1.0d - compressionRatio) + cappedMag;
        var atrFrac = longAtr / lastClose;
        var horizonHours = ComputeHorizonHours(tf, cfg.BreakoutHorizonBars);
        var grossEdgeBps = atrFrac * 10_000d * (cfg.BreakoutGrossEdgeBaseScale + cfg.BreakoutGrossEdgeMagScale * cappedMag) * Math.Sqrt(cfg.BreakoutHorizonBars / 4.0d);
        var totalCostBps = ComputeTotalCostBps(spreadCommBps, financing, direction, horizonHours, decisionTimeUtcMs);
        var netEdgeBps = grossEdgeBps - totalCostBps;
        var sigmaStopFrac = cfg.StopVolatilityMultiple * atrFrac * Math.Sqrt(cfg.BreakoutHorizonBars / 2.0d);
        var stopFrac = ComputeRealizedTailCalibratedStopFraction(bars, cfg.BreakoutLongAtrBars, sigmaStopFrac, cfg.MinStopDistanceFraction, cfg.MaxStopDistanceFraction);
        var confidence = Clamp(0.35d + 0.35d * (1.0d - compressionRatio) + 0.15d * cappedMag, 0.10d, 1.0d);

        return new MultiFamilySignalCandidate(
            Symbol: symbol,
            FamilyId: FamilyBreakoutVolCompression,
            Timeframe: tf,
            Direction: direction,
            RawStrength: rawStrength,
            ExpectedGrossEdgeBps: grossEdgeBps,
            EstimatedCostBps: totalCostBps,
            ExpectedNetEdgeBps: netEdgeBps,
            EstimatedVolatilityBps: atrFrac * 10_000d,
            SuggestedStopDistanceFraction: stopFrac,
            SuggestedHorizonBars: cfg.BreakoutHorizonBars,
            SuggestedHorizonHours: horizonHours,
            Confidence: confidence,
            DecisionTimeUtcMs: decisionTimeUtcMs);
    }

    /// <summary>
    /// Val 8 Component C: Calibrates stop distance against realized ATR and q95 intrabar adverse excursion
    /// over strictly closed causal bars so stops are not narrower than intrabar noise.
    /// </summary>
    private static double ComputeRealizedTailCalibratedStopFraction(
        IReadOnlyList<CausalOhlcvBar> bars,
        int lookback,
        double sigmaStopFraction,
        double minStopFraction,
        double maxStopFraction)
    {
        var n = bars.Count;
        if (n < 2)
            return Clamp(sigmaStopFraction, minStopFraction, maxStopFraction);

        var lastClose = (double)bars[n - 1].Close;
        if (!double.IsFinite(lastClose) || lastClose <= 0d)
            return Clamp(sigmaStopFraction, minStopFraction, maxStopFraction);

        var startIdx = Math.Max(0, n - Math.Max(2, lookback));
        var atr = ComputeAverageTrueRange(bars, startIdx, n - 1);
        var atrStopFloor = atr > 0d ? 1.5d * (atr / lastClose) : 0d;

        var rangeCount = n - startIdx;
        var intrabarRanges = new double[rangeCount];
        for (var i = 0; i < rangeCount; i++)
        {
            var b = bars[startIdx + i];
            var refPx = (double)b.Open > 0d ? (double)b.Open : lastClose;
            var upExc = Math.Max(0d, (double)b.High - refPx) / refPx;
            var dnExc = Math.Max(0d, refPx - (double)b.Low) / refPx;
            intrabarRanges[i] = Math.Max(upExc, dnExc);
        }
        Array.Sort(intrabarRanges);
        var q95Idx = (int)Math.Floor(0.95d * (rangeCount - 1));
        if (q95Idx < 0) q95Idx = 0;
        if (q95Idx >= rangeCount) q95Idx = rangeCount - 1;
        var q95Excursion = intrabarRanges[q95Idx];

        var calibrated = Math.Max(sigmaStopFraction, Math.Max(atrStopFloor, q95Excursion));
        return Clamp(calibrated, minStopFraction, maxStopFraction);
    }

    private static double ComputeReturnStdDev(IReadOnlyList<CausalOhlcvBar> bars, int startIdx, int endIdx)
    {
        var count = 0;
        var sum = 0d;
        var sumSq = 0d;
        var first = Math.Max(1, startIdx);
        for (var i = first; i <= endIdx; i++)
        {
            var prev = (double)bars[i - 1].Close;
            var cur = (double)bars[i].Close;
            if (prev <= 0d) continue;
            var r = (cur - prev) / prev;
            if (!double.IsFinite(r)) continue;
            sum += r;
            sumSq += r * r;
            count++;
        }

        if (count < 2) return 0d;
        var mean = sum / count;
        var variance = (sumSq / count) - (mean * mean);
        return variance > 0d ? Math.Sqrt(variance) : 0d;
    }

    private static double ComputeAverageTrueRange(IReadOnlyList<CausalOhlcvBar> bars, int startIdx, int endIdx)
    {
        var count = 0;
        var trSum = 0d;
        var first = Math.Max(1, startIdx);
        for (var i = first; i <= endIdx; i++)
        {
            var h = (double)bars[i].High;
            var l = (double)bars[i].Low;
            var prevClose = (double)bars[i - 1].Close;
            var tr = Math.Max(h - l, Math.Max(Math.Abs(h - prevClose), Math.Abs(l - prevClose)));
            if (!double.IsFinite(tr) || tr < 0d) continue;
            trSum += tr;
            count++;
        }
        return count > 0 ? trSum / count : 0d;
    }

    private static int ComputeHorizonHours(CausalTimeframe tf, int horizonBars)
    {
        var totalMinutes = (int)tf * Math.Max(1, horizonBars);
        return Math.Max(1, (totalMinutes + 59) / 60);
    }

    private static double ComputeTotalCostBps(
        double spreadCommBps,
        CausalFinancingProfile? financing,
        int direction,
        int horizonHours,
        long decisionTimeUtcMs)
    {
        if (!financing.HasValue)
            return spreadCommBps;

        var swapBps = CausalFinancingCostEstimator.EstimateAdverseSwapBps(
            direction,
            horizonHours,
            decisionTimeUtcMs,
            financing.Value);

        if (!double.IsFinite(swapBps))
            return double.PositiveInfinity;

        return spreadCommBps + swapBps;
    }

    private static double Clamp(double value, double min, double max)
    {
        if (!double.IsFinite(value)) return min;
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}
