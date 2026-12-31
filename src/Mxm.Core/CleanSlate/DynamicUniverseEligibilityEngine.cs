// MXM Val 4 (Stream W4-B) — Dynamic Universe Eligibility & Selection Engine
// for the full eligible Pepperstone Europe Razor (EUR hedged) universe.
//
// Design invariants:
//  * Pure C# .NET 10, deterministic, stateless, zero LocalStorage, zero file I/O,
//    zero Random, zero DateTime.Now/UtcNow, zero Math.Exp (+ - * / Math.Sqrt only).
//  * NEVER hardcodes the 13 annual_2024_2025 symbols as a ceiling or allowlist;
//    evaluates ANY multi-class Pepperstone Europe Razor EUR-hedged symbol catalog
//    (FX majors, FX minors/crosses, index CFDs, metals, energy, crypto/equity CFDs).
//  * Five objective, strictly fail-closed gates:
//      1) Spec integrity, asset-class eligibility & quote causality (rejects future quotes);
//      2) Liquidity, spread cap & minimum causal bar history;
//      3) Complete CostBps (spread + round-trip commission incl. MinimumCommissionPerSideEur
//         at effective volume + causal adverse swap via CausalFinancingCostEstimator + slippage);
//      4) Dynamic capital feasibility (any equityEur: 150 / 300 / 2000+ EUR) with tiered
//         DynamicLeverage margin (via CleanSlateSignalCandidateBuilder) and min-lot WCL
//         against continuous DD floor (0.72 * Peak, mirroring OWNER DD < 30% without
//         modifying NativeContinuousRiskAllocator.cs);
//      5) NET economic edge (ExpectedNetBps > MinExpectedNetBps) & EWMA cross-market
//         diversification ranking (permutation-invariant, Ordinal tie-breaker).
//  * ZERO HARD21 forcing; economic status remains UNDEMONSTRATED until audited real OOS.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public enum PepperstoneAssetClass
{
    Unknown = 0,
    FxMajor = 1,
    FxMinorOrCross = 2,
    IndexCfd = 3,
    MetalCfd = 4,
    EnergyCfd = 5,
    CryptoCfd = 6,
    EquityCfd = 7
}

public sealed record DynamicUniverseEligibilityConfig
{
    public decimal MaxMarginFractionPerSymbol { get; init; } = 0.40m;
    public decimal MaxTotalMarginFraction { get; init; } = 0.50m;
    /// <summary>
    /// Val 1C: RETIRED from the decision (no longer read by the eligibility gate; the min-lot WCL is bounded by the hard room E - F).
    /// Kept only as a validated configuration field because research/wave2eval/Program.cs (shared with #1299) and telemetry set it.
    /// </summary>
    public decimal MaxRiskPerPositionFraction { get; init; } = 0.035m;
    public double DefaultMaxSpreadBps { get; init; } = 25.0d;
    public IReadOnlyDictionary<PepperstoneAssetClass, double>? MaxSpreadBpsByClass { get; init; }
    public double MaxTotalCostBps { get; init; } = 35.0d;
    public int MinValidHistoryBars { get; init; } = 120;
    public long MaxQuoteAgeMs { get; init; } = 3_600_000L;
    public int DefaultHorizonHours { get; init; } = 24;
    public double MinExpectedNetBps { get; init; } = 0.0d;
    public bool RequirePositiveExpectedNetEdge { get; init; } = true;
    public bool RequireCanonicalDailySwapSchedule { get; init; } = true;
    public bool RequireCanCrossClose { get; init; } = true;
    public double CorrelationPenaltyWeight { get; init; } = 0.50d;
    public int MaxSelectedSymbols { get; init; } = 0;
    public IReadOnlySet<PepperstoneAssetClass>? AllowedAssetClasses { get; init; }
    /// <summary>
    /// EXP-C1 (opt-in, default false). Val 1C: the per-position min-lot WCL cap is the hard room E - floor with the flag on or off
    /// (the 0.40 factor cap and MaxRiskPerPositionFraction are retired); the flag no longer changes the gate.
    /// </summary>
    public bool ExpC1UnifiedPositionWclCap { get; init; }
}

public sealed record DynamicUniverseAccountState(
    decimal EquityEur,
    decimal PeakEquityEur,
    decimal UsedMarginEur,
    decimal FreeMarginEur,
    long AsOfUtcMs);

public sealed record DynamicUniverseSymbolSpec(
    string Symbol,
    PepperstoneAssetClass AssetClass,
    string Factor,
    decimal Bid,
    decimal Ask,
    decimal EurPerUnitPerPrice,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal MaxVolumeUnits,
    decimal CommissionPerSidePerUnitEur,
    decimal MinimumCommissionPerSideEur,
    decimal PnlConversionFeeRate,
    decimal AccountPreciseLeverage,
    IReadOnlyList<DynamicLeverageTierSpec>? DynamicLeverageTiers,
    CausalFinancingProfile FinancingProfile,
    bool UsesCanonicalDailySwapSchedule,
    bool CanCrossClose,
    bool MarketIsOpened,
    int ValidHistoryBars,
    long LastQuoteTimestampUtcMs,
    double StopDistanceFraction,
    double AdverseSlippageBps,
    decimal GapFractionQ99,
    double ExpectedGrossEdgeBps,
    int CandidateDirection = 0,
    int? HorizonHours = null,
    decimal ExistingSymbolNotionalEur = 0m,
    string? QuoteAsset = null);

public sealed record DynamicUniverseSymbolAssessment(
    string Symbol,
    PepperstoneAssetClass AssetClass,
    string Factor,
    bool Eligible,
    string? RejectionReason,
    decimal MinLotNotionalEur,
    decimal MinLotMarginEur,
    decimal EffectiveLeverage,
    decimal MinLotWclEur,
    double SpreadBps,
    double RoundTripCommissionBps,
    double CausalAdverseSwapBps,
    double AdverseSlippageBps,
    double TotalCostBps,
    double ExpectedGrossEdgeBps,
    double ExpectedNetBps,
    double ExpectedNetEurAtMinLot,
    double AverageAbsoluteCorrelation,
    double DiversificationMultiplier,
    double RiskAdjustedNetScore,
    double PnlConversionCostBps = 0d);

public sealed record DynamicUniverseSelectionResult(
    bool AccountStateValid,
    string? AccountFailureReason,
    long AsOfUtcMs,
    decimal EquityEur,
    decimal PeakEquityEur,
    decimal ContinuousFloorEur,
    IReadOnlyList<DynamicUniverseSymbolAssessment> SelectedSymbols,
    IReadOnlyList<DynamicUniverseSymbolAssessment> AllAssessments);

public static class DynamicUniverseEligibilityEngine
{
    public const double MaxAllowedStopDistanceFraction = CleanSlateSignalCandidateBuilder.MaxStopDistanceFraction;
    public const int MaxAllowedHorizonHours = 8_760;
    public const long MaxAllowedUtcMs = 4_102_444_800_000L; // 2100-01-01T00:00:00Z

    public static DynamicUniverseSelectionResult Evaluate(
        DynamicUniverseAccountState? account,
        IReadOnlyList<DynamicUniverseSymbolSpec>? specs,
        DynamicUniverseEligibilityConfig? config = null,
        CrossMarketIntelligenceEngine? crossMarket = null)
    {
        var cfg = config ?? new DynamicUniverseEligibilityConfig();

        if (!TryValidateConfig(cfg, out var cfgError))
        {
            return new DynamicUniverseSelectionResult(
                AccountStateValid: false,
                AccountFailureReason: cfgError,
                AsOfUtcMs: account?.AsOfUtcMs ?? 0L,
                EquityEur: account?.EquityEur ?? 0m,
                PeakEquityEur: account?.PeakEquityEur ?? 0m,
                ContinuousFloorEur: 0m,
                SelectedSymbols: Array.Empty<DynamicUniverseSymbolAssessment>(),
                AllAssessments: Array.Empty<DynamicUniverseSymbolAssessment>());
        }

        if (account is null ||
            account.EquityEur <= 0m ||
            account.PeakEquityEur <= 0m ||
            account.PeakEquityEur < account.EquityEur ||
            account.UsedMarginEur < 0m ||
            account.FreeMarginEur < 0m ||
            account.FreeMarginEur > account.EquityEur ||
            account.UsedMarginEur > account.EquityEur - account.FreeMarginEur ||
            account.AsOfUtcMs <= 0L ||
            account.AsOfUtcMs > MaxAllowedUtcMs)
        {
            return new DynamicUniverseSelectionResult(
                AccountStateValid: false,
                AccountFailureReason: "REJECT_INVALID_ACCOUNT_STATE",
                AsOfUtcMs: account?.AsOfUtcMs ?? 0L,
                EquityEur: account?.EquityEur ?? 0m,
                PeakEquityEur: account?.PeakEquityEur ?? 0m,
                ContinuousFloorEur: 0m,
                SelectedSymbols: Array.Empty<DynamicUniverseSymbolAssessment>(),
                AllAssessments: Array.Empty<DynamicUniverseSymbolAssessment>());
        }

        // R1-M1: Strictly causal guard on CrossMarketIntelligenceEngine — never consume future bars.
        if (crossMarket is not null && crossMarket.LatestState.TimestampUtcMs > account.AsOfUtcMs)
        {
            return new DynamicUniverseSelectionResult(
                AccountStateValid: false,
                AccountFailureReason: "REJECT_FUTURE_CROSSMARKET_LOOKAHEAD",
                AsOfUtcMs: account.AsOfUtcMs,
                EquityEur: account.EquityEur,
                PeakEquityEur: account.PeakEquityEur,
                ContinuousFloorEur: 0m,
                SelectedSymbols: Array.Empty<DynamicUniverseSymbolAssessment>(),
                AllAssessments: Array.Empty<DynamicUniverseSymbolAssessment>());
        }

        decimal floorEur;
        try
        {
            floorEur = NativeContinuousRiskAllocator.AdmissionFloorEur(account.PeakEquityEur); // Wave 1A m1: single Core F_t
        }
        catch (OverflowException)
        {
            return new DynamicUniverseSelectionResult(
                AccountStateValid: false,
                AccountFailureReason: "REJECT_ACCOUNT_FLOOR_OVERFLOW",
                AsOfUtcMs: account.AsOfUtcMs,
                EquityEur: account.EquityEur,
                PeakEquityEur: account.PeakEquityEur,
                ContinuousFloorEur: 0m,
                SelectedSymbols: Array.Empty<DynamicUniverseSymbolAssessment>(),
                AllAssessments: Array.Empty<DynamicUniverseSymbolAssessment>());
        }

        if (specs is null || specs.Count == 0)
        {
            return new DynamicUniverseSelectionResult(
                AccountStateValid: true,
                AccountFailureReason: null,
                AsOfUtcMs: account.AsOfUtcMs,
                EquityEur: account.EquityEur,
                PeakEquityEur: account.PeakEquityEur,
                ContinuousFloorEur: floorEur,
                SelectedSymbols: Array.Empty<DynamicUniverseSymbolAssessment>(),
                AllAssessments: Array.Empty<DynamicUniverseSymbolAssessment>());
        }

        // Canonicalize input order by Ordinal symbol name before evaluation so
        // duplicate detection and all downstream aggregations are 100% permutation-invariant.
        var orderedSpecs = new List<DynamicUniverseSymbolSpec?>(specs.Count);
        for (var i = 0; i < specs.Count; i++)
            orderedSpecs.Add(specs[i]);

        orderedSpecs.Sort(static (a, b) =>
        {
            var sa = a?.Symbol ?? string.Empty;
            var sb = b?.Symbol ?? string.Empty;
            return string.CompareOrdinal(sa, sb);
        });

        // Count duplicate normalized symbol names (fail-closed: whitespace-padded collisions are also caught).
        var symbolCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < orderedSpecs.Count; i++)
        {
            var sym = orderedSpecs[i]?.Symbol;
            if (!string.IsNullOrWhiteSpace(sym))
            {
                var normSym = sym.Trim();
                symbolCounts[normSym] = symbolCounts.TryGetValue(normSym, out var c) ? c + 1 : 1;
            }
        }

        var provisional = new List<DynamicUniverseSymbolAssessment>(orderedSpecs.Count);
        var eligibleIndices = new List<int>(orderedSpecs.Count);

        for (var i = 0; i < orderedSpecs.Count; i++)
        {
            var spec = orderedSpecs[i];
            var assessment = EvaluateSingle(spec, account, floorEur, cfg, symbolCounts);
            if (assessment.Eligible)
                eligibleIndices.Add(provisional.Count);
            provisional.Add(assessment);
        }

        // Phase 2: apply strictly causal EWMA cross-market diversification adjustment
        // across structurally eligible symbols (permutation-invariant).
        var finalAssessments = new List<DynamicUniverseSymbolAssessment>(provisional.Count);
        var eligibleSymbols = new List<string>(eligibleIndices.Count);
        for (var i = 0; i < eligibleIndices.Count; i++)
            eligibleSymbols.Add(provisional[eligibleIndices[i]].Symbol);

        for (var i = 0; i < provisional.Count; i++)
        {
            var a = provisional[i];
            if (!a.Eligible)
            {
                finalAssessments.Add(a);
                continue;
            }

            var avgAbsCorr = ComputeAverageAbsoluteCorrelation(a.Symbol, eligibleSymbols, crossMarket);
            var divMult = 1.0d - cfg.CorrelationPenaltyWeight * avgAbsCorr;
            if (!double.IsFinite(divMult) || divMult < 0d)
                divMult = 0d;

            var rawScore = a.MinLotWclEur > 0m
                ? a.ExpectedNetEurAtMinLot / (double)a.MinLotWclEur
                : double.NaN;
            // R1-M3: Correlation penalty ALWAYS reduces score regardless of sign.
            var score = double.IsFinite(rawScore)
                ? (rawScore >= 0d ? rawScore * divMult : rawScore * (2.0d - divMult))
                : double.NaN;

            if (!double.IsFinite(score))
            {
                finalAssessments.Add(a with
                {
                    Eligible = false,
                    RejectionReason = "REJECT_NON_FINITE_RANKING_SCORE",
                    AverageAbsoluteCorrelation = avgAbsCorr,
                    DiversificationMultiplier = divMult,
                    RiskAdjustedNetScore = 0d
                });
            }
            else
            {
                finalAssessments.Add(a with
                {
                    AverageAbsoluteCorrelation = avgAbsCorr,
                    DiversificationMultiplier = divMult,
                    RiskAdjustedNetScore = score
                });
            }
        }

        // Deterministic ranking of eligible symbols.
        var rankedEligible = new List<DynamicUniverseSymbolAssessment>(eligibleIndices.Count);
        for (var i = 0; i < finalAssessments.Count; i++)
        {
            if (finalAssessments[i].Eligible)
                rankedEligible.Add(finalAssessments[i]);
        }

        rankedEligible.Sort(static (a, b) =>
        {
            var cmp = b.RiskAdjustedNetScore.CompareTo(a.RiskAdjustedNetScore);
            if (cmp != 0) return cmp;
            cmp = b.ExpectedNetBps.CompareTo(a.ExpectedNetBps);
            if (cmp != 0) return cmp;
            cmp = a.TotalCostBps.CompareTo(b.TotalCostBps);
            if (cmp != 0) return cmp;
            return string.CompareOrdinal(a.Symbol, b.Symbol);
        });

        if (cfg.MaxSelectedSymbols > 0 && rankedEligible.Count > cfg.MaxSelectedSymbols)
        {
            rankedEligible.RemoveRange(cfg.MaxSelectedSymbols, rankedEligible.Count - cfg.MaxSelectedSymbols);
        }

        return new DynamicUniverseSelectionResult(
            AccountStateValid: true,
            AccountFailureReason: null,
            AsOfUtcMs: account.AsOfUtcMs,
            EquityEur: account.EquityEur,
            PeakEquityEur: account.PeakEquityEur,
            ContinuousFloorEur: floorEur,
            SelectedSymbols: rankedEligible,
            AllAssessments: finalAssessments);
    }

    private static bool TryValidateConfig(DynamicUniverseEligibilityConfig cfg, out string? error)
    {
        error = null;
        if (cfg.MaxMarginFractionPerSymbol <= 0m || cfg.MaxMarginFractionPerSymbol > 1m ||
            cfg.MaxTotalMarginFraction <= 0m || cfg.MaxTotalMarginFraction > 1m ||
            cfg.MaxRiskPerPositionFraction <= 0m || cfg.MaxRiskPerPositionFraction > 1m)
        {
            error = "REJECT_INVALID_CONFIG_FRACTIONS";
            return false;
        }
        if (!double.IsFinite(cfg.DefaultMaxSpreadBps) || cfg.DefaultMaxSpreadBps <= 0d ||
            !double.IsFinite(cfg.MaxTotalCostBps) || cfg.MaxTotalCostBps <= 0d ||
            !double.IsFinite(cfg.MinExpectedNetBps) || cfg.MinExpectedNetBps < 0d ||
            !double.IsFinite(cfg.CorrelationPenaltyWeight) || cfg.CorrelationPenaltyWeight < 0d || cfg.CorrelationPenaltyWeight > 1d)
        {
            error = "REJECT_INVALID_CONFIG_THRESHOLDS";
            return false;
        }
        if (cfg.MaxSpreadBpsByClass is not null)
        {
            foreach (var kv in cfg.MaxSpreadBpsByClass)
            {
                if (kv.Key == PepperstoneAssetClass.Unknown || !double.IsFinite(kv.Value) || kv.Value <= 0d)
                {
                    error = "REJECT_INVALID_CONFIG_CLASS_SPREAD_CAP";
                    return false;
                }
            }
        }
        if (cfg.MinValidHistoryBars < 0 || cfg.MaxQuoteAgeMs < 0L ||
            cfg.DefaultHorizonHours <= 0 || cfg.DefaultHorizonHours > MaxAllowedHorizonHours ||
            cfg.MaxSelectedSymbols < 0)
        {
            error = "REJECT_INVALID_CONFIG_BOUNDS";
            return false;
        }
        return true;
    }

    private static DynamicUniverseSymbolAssessment Reject(
        string symbol,
        PepperstoneAssetClass assetClass,
        string factor,
        string reason,
        decimal minLotNotionalEur = 0m,
        decimal minLotMarginEur = 0m,
        decimal effectiveLeverage = 0m,
        decimal minLotWclEur = 0m,
        double spreadBps = 0d,
        double roundTripCommBps = 0d,
        double causalSwapBps = 0d,
        double adverseSlippageBps = 0d,
        double totalCostBps = 0d,
        double expectedGrossBps = 0d,
        double expectedNetBps = 0d,
        double expectedNetEur = 0d,
        double pnlConversionCostBps = 0d) =>
        new(
            Symbol: symbol,
            AssetClass: assetClass,
            Factor: factor,
            Eligible: false,
            RejectionReason: reason,
            MinLotNotionalEur: minLotNotionalEur,
            MinLotMarginEur: minLotMarginEur,
            EffectiveLeverage: effectiveLeverage,
            MinLotWclEur: minLotWclEur,
            SpreadBps: spreadBps,
            RoundTripCommissionBps: roundTripCommBps,
            CausalAdverseSwapBps: causalSwapBps,
            AdverseSlippageBps: adverseSlippageBps,
            TotalCostBps: totalCostBps,
            ExpectedGrossEdgeBps: expectedGrossBps,
            ExpectedNetBps: expectedNetBps,
            ExpectedNetEurAtMinLot: expectedNetEur,
            AverageAbsoluteCorrelation: 0d,
            DiversificationMultiplier: 1d,
            RiskAdjustedNetScore: 0d,
            PnlConversionCostBps: pnlConversionCostBps);

    private static DynamicUniverseSymbolAssessment EvaluateSingle(
        DynamicUniverseSymbolSpec? spec,
        DynamicUniverseAccountState account,
        decimal floorEur,
        DynamicUniverseEligibilityConfig cfg,
        Dictionary<string, int> symbolCounts)
    {
        if (spec is null)
            return Reject(string.Empty, PepperstoneAssetClass.Unknown, string.Empty, "REJECT_NULL_SPEC");

        var sym = spec.Symbol ?? string.Empty;
        var factor = spec.Factor ?? string.Empty;

        // Gate 0: Spec integrity, metadata normalization, duplicate check & asset class eligibility.
        if (string.IsNullOrWhiteSpace(sym) || string.IsNullOrWhiteSpace(factor))
            return Reject(sym, spec.AssetClass, factor, "REJECT_BLANK_METADATA");

        if (!string.Equals(sym, sym.Trim(), StringComparison.Ordinal) ||
            !string.Equals(factor, factor.Trim(), StringComparison.Ordinal))
            return Reject(sym, spec.AssetClass, factor, "REJECT_UNNORMALIZED_METADATA");

        if (symbolCounts.TryGetValue(sym, out var dupCount) && dupCount > 1)
            return Reject(sym, spec.AssetClass, factor, "REJECT_DUPLICATE_SYMBOL");

        if (spec.AssetClass == PepperstoneAssetClass.Unknown ||
            (cfg.AllowedAssetClasses is not null && !cfg.AllowedAssetClasses.Contains(spec.AssetClass)))
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_INELIGIBLE_ASSET_CLASS");
        }

        if (!double.IsFinite(spec.ExpectedGrossEdgeBps) ||
            !double.IsFinite(spec.StopDistanceFraction) ||
            !double.IsFinite(spec.AdverseSlippageBps) ||
            !double.IsFinite(spec.FinancingProfile.SwapLongBpsPerDay) ||
            !double.IsFinite(spec.FinancingProfile.SwapShortBpsPerDay))
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_NON_FINITE_SPEC");
        }

        var horizonHours = spec.HorizonHours ?? cfg.DefaultHorizonHours;
        if (horizonHours <= 0 || horizonHours > MaxAllowedHorizonHours ||
            spec.CandidateDirection is < -1 or > 1 ||
            spec.StopDistanceFraction <= 0d || spec.StopDistanceFraction > MaxAllowedStopDistanceFraction ||
            spec.AdverseSlippageBps < 0d ||
            spec.EurPerUnitPerPrice <= 0m ||
            spec.MinVolumeUnits <= 0m ||
            spec.VolumeStepUnits <= 0m ||
            spec.MaxVolumeUnits < spec.MinVolumeUnits ||
            spec.CommissionPerSidePerUnitEur < 0m ||
            spec.MinimumCommissionPerSideEur < 0m ||
            spec.PnlConversionFeeRate < 0m || spec.PnlConversionFeeRate >= 1m ||
            spec.AccountPreciseLeverage <= 0m ||
            spec.GapFractionQ99 < 0m ||
            spec.ExistingSymbolNotionalEur < 0m ||
            spec.FinancingProfile.RolloverHourUtc is < 0 or > 23)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_INVALID_SPEC");
        }

        if (cfg.RequireCanonicalDailySwapSchedule && !spec.UsesCanonicalDailySwapSchedule)
            return Reject(sym, spec.AssetClass, factor, "REJECT_UNSUPPORTED_SWAP_SCHEDULE");

        if (cfg.RequireCanCrossClose && !spec.CanCrossClose)
            return Reject(sym, spec.AssetClass, factor, "REJECT_CANNOT_CROSS_CLOSE");

        if (!spec.MarketIsOpened)
            return Reject(sym, spec.AssetClass, factor, "REJECT_MARKET_CLOSED");

        // Gate 1: Liquidity, quote causality, spread & causal bar history.
        // Track A PR-A1 (A3/IV.9): bid == ask is a valid zero-spread Razor quote (e.g. EURUSD); only a crossed
        // (ask < bid) or non-positive quote is rejected fail-closed. Reason code kept for telemetry continuity.
        if (spec.Bid <= 0m || spec.Ask <= 0m || spec.Ask < spec.Bid)
            return Reject(sym, spec.AssetClass, factor, "REJECT_ZERO_OR_CROSSED_SPREAD");

        if (spec.LastQuoteTimestampUtcMs <= 0L)
            return Reject(sym, spec.AssetClass, factor, "REJECT_MISSING_QUOTE_TIMESTAMP");

        if (spec.LastQuoteTimestampUtcMs > account.AsOfUtcMs)
            return Reject(sym, spec.AssetClass, factor, "REJECT_FUTURE_QUOTE_LOOKAHEAD");

        if (account.AsOfUtcMs - spec.LastQuoteTimestampUtcMs > cfg.MaxQuoteAgeMs)
            return Reject(sym, spec.AssetClass, factor, "REJECT_STALE_QUOTE");

        if (spec.ValidHistoryBars < cfg.MinValidHistoryBars)
            return Reject(sym, spec.AssetClass, factor, "REJECT_INSUFFICIENT_HISTORY");

        decimal mid;
        double spreadBps;
        try
        {
            mid = checked((spec.Bid + spec.Ask) / 2m);
            if (mid <= 0m)
                return Reject(sym, spec.AssetClass, factor, "REJECT_INVALID_MID_PRICE");
            spreadBps = (double)(checked((spec.Ask - spec.Bid) / mid) * 10_000m);
        }
        catch (OverflowException)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_SPREAD_OVERFLOW");
        }

        var maxSpreadBps = cfg.DefaultMaxSpreadBps;
        if (cfg.MaxSpreadBpsByClass is not null &&
            cfg.MaxSpreadBpsByClass.TryGetValue(spec.AssetClass, out var classCap) &&
            double.IsFinite(classCap) && classCap > 0d)
        {
            maxSpreadBps = classCap;
        }

        // Track A PR-A1 R2 (R1-B1): zero spread (Ask == Bid > 0, Razor) is liquid; only non-finite, negative or too-wide fails closed.
        if (!double.IsFinite(spreadBps) || spreadBps < 0d || spreadBps > maxSpreadBps)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_ILLIQUID_SPREAD", spreadBps: spreadBps);
        }

        // Gate 2: Complete CostBps (spread + round-trip commission incl. MinimumCommissionPerSideEur + causal swap + slippage).
        decimal minLotNotionalEur;
        decimal roundTripCommissionEur;
        double roundTripCommissionBps;
        try
        {
            minLotNotionalEur = checked(spec.MinVolumeUnits * mid * spec.EurPerUnitPerPrice);
            if (minLotNotionalEur <= 0m)
                return Reject(sym, spec.AssetClass, factor, "REJECT_INVALID_MIN_LOT_NOTIONAL", spreadBps: spreadBps);

            var proportionalSideComm = checked(spec.MinVolumeUnits * spec.CommissionPerSidePerUnitEur);
            var effectiveSideComm = TrackACostAccounting.EffectiveSideCommissionEur(proportionalSideComm, spec.MinimumCommissionPerSideEur);
            roundTripCommissionEur = checked(effectiveSideComm * 2m);
            roundTripCommissionBps = (double)(roundTripCommissionEur / minLotNotionalEur * 10_000m);
        }
        catch (OverflowException)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_COST_OVERFLOW", spreadBps: spreadBps);
        }

        double causalAdverseSwapBps;
        if (spec.CandidateDirection == 0)
        {
            var longAdv = CausalFinancingCostEstimator.EstimateAdverseSwapBps(1, horizonHours, account.AsOfUtcMs, spec.FinancingProfile);
            var shortAdv = CausalFinancingCostEstimator.EstimateAdverseSwapBps(-1, horizonHours, account.AsOfUtcMs, spec.FinancingProfile);
            if (!double.IsFinite(longAdv) || !double.IsFinite(shortAdv))
            {
                return Reject(sym, spec.AssetClass, factor, "REJECT_NON_FINITE_SWAP",
                    minLotNotionalEur: minLotNotionalEur, spreadBps: spreadBps, roundTripCommBps: roundTripCommissionBps);
            }
            causalAdverseSwapBps = longAdv >= shortAdv ? longAdv : shortAdv;
        }
        else
        {
            causalAdverseSwapBps = CausalFinancingCostEstimator.EstimateAdverseSwapBps(
                spec.CandidateDirection, horizonHours, account.AsOfUtcMs, spec.FinancingProfile);
            if (!double.IsFinite(causalAdverseSwapBps))
            {
                return Reject(sym, spec.AssetClass, factor, "REJECT_NON_FINITE_SWAP",
                    minLotNotionalEur: minLotNotionalEur, spreadBps: spreadBps, roundTripCommBps: roundTripCommissionBps);
            }
        }

        // P1: Wire PnlConversionFeeRate genuinely on realized/expected PnL for non-EUR quoted symbols
        // (Pepperstone Europe Razor EUR hedged: EUR-quoted symbols have 0 conversion fee; non-EUR symbols
        // incur PnlConversionFeeRate on converted PnL, never on 100% of notional).
        var taxonomy = PepperstoneSymbolTaxonomy.Classify(sym, spec.QuoteAsset);
        var pnlConversionCostBps = (!taxonomy.IsEurQuoted && spec.PnlConversionFeeRate > 0m && spec.ExpectedGrossEdgeBps > 0d)
            ? (double)spec.PnlConversionFeeRate * spec.ExpectedGrossEdgeBps
            : 0d;
        var totalCostBps = spreadBps + roundTripCommissionBps + causalAdverseSwapBps + spec.AdverseSlippageBps + pnlConversionCostBps;
        if (!double.IsFinite(totalCostBps) || totalCostBps > cfg.MaxTotalCostBps)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_COST_EXCEEDS_CAP",
                minLotNotionalEur: minLotNotionalEur,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps);
        }

        // Gate 3 & 4: Tiered DynamicLeverage margin & dynamic capital feasibility (margin + min-lot WCL vs DD floor).
        var tieredMargin = CleanSlateSignalCandidateBuilder.ComputeTieredDynamicLeverageMarginEur(
            volumeUnits: spec.MinVolumeUnits,
            referencePrice: mid,
            eurPerUnitPerPrice: spec.EurPerUnitPerPrice,
            tiers: spec.DynamicLeverageTiers,
            accountPreciseLeverage: spec.AccountPreciseLeverage,
            existingSymbolNotionalEur: spec.ExistingSymbolNotionalEur);

        if (!tieredMargin.HasValue || tieredMargin.Value <= 0m)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_INVALID_DYNAMIC_LEVERAGE_TIERS",
                minLotNotionalEur: minLotNotionalEur,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps);
        }

        var minLotMarginEur = tieredMargin.Value;
        decimal effectiveLeverage;
        decimal maxSymbolMarginEur;
        decimal maxTotalMarginEur;
        decimal projectedUsedMarginEur;
        try
        {
            effectiveLeverage = minLotNotionalEur / minLotMarginEur;
            maxSymbolMarginEur = checked(account.EquityEur * cfg.MaxMarginFractionPerSymbol);
            maxTotalMarginEur = checked(account.EquityEur * cfg.MaxTotalMarginFraction);
            projectedUsedMarginEur = checked(account.UsedMarginEur + minLotMarginEur);
        }
        catch (OverflowException)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_MARGIN_OVERFLOW",
                minLotNotionalEur: minLotNotionalEur,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps);
        }

        if (minLotMarginEur > maxSymbolMarginEur ||
            minLotMarginEur > account.FreeMarginEur ||
            projectedUsedMarginEur > maxTotalMarginEur)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_UNFEASIBLE_MIN_LOT_MARGIN",
                minLotNotionalEur: minLotNotionalEur,
                minLotMarginEur: minLotMarginEur,
                effectiveLeverage: effectiveLeverage,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps);
        }

        // Continuous drawdown floor & min-lot worst-case loss check.
        var headroomEur = account.EquityEur - floorEur;
        if (headroomEur <= 0m)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_EQUITY_AT_OR_BELOW_DD_FLOOR",
                minLotNotionalEur: minLotNotionalEur,
                minLotMarginEur: minLotMarginEur,
                effectiveLeverage: effectiveLeverage,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps);
        }

        decimal minLotWclEur;
        decimal maxPositionWclEur;
        try
        {
            var stopFracDec = (decimal)spec.StopDistanceFraction;
            var slipFracDec = (decimal)(spec.AdverseSlippageBps / 10_000d);
            var swapFracDec = (decimal)(causalAdverseSwapBps / 10_000d);
            var spreadHalfDec = (decimal)(spreadBps / 20_000d);
            // R1-m3: Conservative adverse loss at MinVolumeUnits: stop + half-spread close + slippage + gap + causal swap + non-EUR PnL conversion fee + round-trip commission.
            var priceMoveWclEur = checked(minLotNotionalEur * (stopFracDec + spreadHalfDec + slipFracDec + spec.GapFractionQ99 + swapFracDec));
            var pnlConvWclEur = (!taxonomy.IsEurQuoted && spec.PnlConversionFeeRate > 0m)
                ? checked(priceMoveWclEur * spec.PnlConversionFeeRate)
                : 0m;
            minLotWclEur = checked(priceMoveWclEur + pnlConvWclEur + roundTripCommissionEur);
            // Val 1C (R3 v3 §6B / M3): the fixed per-position fractions (MaxRiskPerPositionFraction 0.035 / runtime 0.06 and the
            // EXP-C1 0.40 factor cap) are RETIRED from the decision; the min-lot WCL is bounded only by the hard Core room E - F,
            // the same bound as the allocator's single empty-book minimum-lot re-entry. Sizing above that is the allocator's.
            maxPositionWclEur = headroomEur;
        }
        catch (OverflowException)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_WCL_OVERFLOW",
                minLotNotionalEur: minLotNotionalEur,
                minLotMarginEur: minLotMarginEur,
                effectiveLeverage: effectiveLeverage,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps);
        }

        if (minLotWclEur <= 0m || minLotWclEur > maxPositionWclEur)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_UNFEASIBLE_MIN_LOT_RISK",
                minLotNotionalEur: minLotNotionalEur,
                minLotMarginEur: minLotMarginEur,
                effectiveLeverage: effectiveLeverage,
                minLotWclEur: minLotWclEur,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps);
        }

        // Gate 5: NET economic edge (after full CostBps).
        var expectedNetBps = spec.ExpectedGrossEdgeBps - totalCostBps;
        var expectedNetEur = (double)minLotNotionalEur * (expectedNetBps / 10_000d);

        if (!double.IsFinite(expectedNetBps) || !double.IsFinite(expectedNetEur))
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_NON_FINITE_NET_EDGE",
                minLotNotionalEur: minLotNotionalEur,
                minLotMarginEur: minLotMarginEur,
                effectiveLeverage: effectiveLeverage,
                minLotWclEur: minLotWclEur,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps);
        }

        if (cfg.RequirePositiveExpectedNetEdge && expectedNetBps <= cfg.MinExpectedNetBps)
        {
            return Reject(sym, spec.AssetClass, factor, "REJECT_NON_POSITIVE_NET_EDGE",
                minLotNotionalEur: minLotNotionalEur,
                minLotMarginEur: minLotMarginEur,
                effectiveLeverage: effectiveLeverage,
                minLotWclEur: minLotWclEur,
                spreadBps: spreadBps,
                roundTripCommBps: roundTripCommissionBps,
                causalSwapBps: causalAdverseSwapBps,
                adverseSlippageBps: spec.AdverseSlippageBps,
                totalCostBps: totalCostBps,
                expectedGrossBps: spec.ExpectedGrossEdgeBps,
                expectedNetBps: expectedNetBps,
                expectedNetEur: expectedNetEur);
        }

        return new DynamicUniverseSymbolAssessment(
            Symbol: sym,
            AssetClass: spec.AssetClass,
            Factor: factor,
            Eligible: true,
            RejectionReason: null,
            MinLotNotionalEur: minLotNotionalEur,
            MinLotMarginEur: minLotMarginEur,
            EffectiveLeverage: effectiveLeverage,
            MinLotWclEur: minLotWclEur,
            SpreadBps: spreadBps,
            RoundTripCommissionBps: roundTripCommissionBps,
            CausalAdverseSwapBps: causalAdverseSwapBps,
            AdverseSlippageBps: spec.AdverseSlippageBps,
            TotalCostBps: totalCostBps,
            ExpectedGrossEdgeBps: spec.ExpectedGrossEdgeBps,
            ExpectedNetBps: expectedNetBps,
            ExpectedNetEurAtMinLot: expectedNetEur,
            AverageAbsoluteCorrelation: 0d,
            DiversificationMultiplier: 1d,
            RiskAdjustedNetScore: 0d,
            PnlConversionCostBps: pnlConversionCostBps);
    }

    private static double ComputeAverageAbsoluteCorrelation(
        string symbol,
        List<string> peerSymbols,
        CrossMarketIntelligenceEngine? crossMarket)
    {
        if (crossMarket is null || peerSymbols.Count <= 1)
            return 0d;

        var sumAbs = 0d;
        var count = 0;
        for (var i = 0; i < peerSymbols.Count; i++)
        {
            var peer = peerSymbols[i];
            if (string.Equals(symbol, peer, StringComparison.Ordinal))
                continue;

            var rho = crossMarket.GetCorrelation(symbol, peer);
            if (!double.IsFinite(rho))
                continue;

            var absRho = rho < 0d ? -rho : rho;
            if (absRho > 1d) absRho = 1d;
            sumAbs += absRho;
            count++;
        }

        return count > 0 ? sumAbs / count : 0d;
    }
}
