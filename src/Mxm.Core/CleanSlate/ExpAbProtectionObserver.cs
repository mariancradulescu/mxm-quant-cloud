// MXM EXP-AB (2026-12-25) — IA-1287-m4: protection flags observed from the REAL runtime configuration (never literals).
// SCOPE: DEV_WAVE2EVAL_ONLY. The Dev evaluator passes the configuration objects it actually uses (allocator, executive
// universe partition, unit-economics adapter = SOFT_DEMOTED, XIX-A execution gate, DD throttle) plus the canonical-capital
// facts. Each value is compared with the value pinned here from main 1e67efaf (preregistration of EXP-AB). Any difference
// in the relaxing OR tightening direction sets the corresponding flag, which makes the EXP-AB reading fail closed
// (MXM_EXP_AB_PROTECTION_CHANGED): a protection change is never mixed into a Track A/B measurement.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record ExpAbProtectionState(
    bool RiskLimitsChanged,
    bool SoftDemotedRelaxed,
    bool XixaBreakerRelaxed,
    IReadOnlyList<string> Mismatches);

public static class ExpAbProtectionObserver
{
    public const string Baseline = "PINNED_FROM_MAIN_1e67efaf_EXP_AB_PREREGISTRATION";

    public static ExpAbProtectionState Observe(
        decimal initialCapitalEur,
        bool nonCanonical,
        ContinuousRiskConfig allocatorConfig,
        UniversePartitionConfig partitionConfig,
        CausalUnitEconomicsAdapterConfig adapterConfig,
        ExecutionUnitEconomicsConfig xixaConfig,
        ProgressiveDdThrottleConfig ddThrottleConfig)
    {
        var mis = new List<string>();
        bool risk = false, soft = false, xixa = false;
        void R(bool same, string name) { if (!same) { risk = true; mis.Add("risk:" + name); } }
        void S(bool same, string name) { if (!same) { soft = true; mis.Add("softDemoted:" + name); } }
        void X(bool same, string name) { if (!same) { xixa = true; mis.Add("xixaBreaker:" + name); } }

        // capital / DD < 30% / caps
        R(initialCapitalEur == 300m, "initialCapitalEur");
        R(!nonCanonical, "nonCanonical");
        R(NativeContinuousRiskAllocator.InitialCapitalEur == 300m, "allocator.InitialCapitalEur");
        R(NativeContinuousRiskAllocator.FloorFraction == 0.70m, "allocator.FloorFraction(DD<30%)");
        R(allocatorConfig is not null, "allocatorConfig");
        if (allocatorConfig is not null)
        {
            R(allocatorConfig.MinAdverseSlippageFractionOfPrice == 0.00002m, "allocator.MinAdverseSlippageFractionOfPrice");
            R(allocatorConfig.MinGapReserveFraction == 0.001m, "allocator.MinGapReserveFraction");
            R(allocatorConfig.FxGapReserveFloor == 0.020m, "allocator.FxGapReserveFloor");
            R(allocatorConfig.MetalGapReserveFloor == 0.030m, "allocator.MetalGapReserveFloor");
            R(allocatorConfig.IndexGapReserveFloor == 0.025m, "allocator.IndexGapReserveFloor");
            R(allocatorConfig.CryptoFlashGapReserveFloor == 0.050m, "allocator.CryptoFlashGapReserveFloor");
            R(allocatorConfig.EquityGapReserveFloor == 0.030m, "allocator.EquityGapReserveFloor");
            R(allocatorConfig.EnergyGapReserveFloor == 0.030m, "allocator.EnergyGapReserveFloor");
            R(allocatorConfig.UnknownGapReserveFloor == 0.030m, "allocator.UnknownGapReserveFloor");
            R(allocatorConfig.MaxReferencePriceDeviationFraction == 0.05m, "allocator.MaxReferencePriceDeviationFraction");
        }
        R(partitionConfig is not null && partitionConfig.MaxMinLotMarginFractionOfEquity == 0.35m, "partition.MaxMinLotMarginFractionOfEquity");
        R(partitionConfig is not null && partitionConfig.MaxMinLotWorstCaseLossFractionOfEquity == 0.045m, "partition.MaxMinLotWorstCaseLossFractionOfEquity");
        R(CausalUnitEconomicsGovernance.DefaultFloorFraction == NativeContinuousRiskAllocator.FloorFraction + NativeContinuousRiskAllocator.SafetyBufferFraction, "twoTier.FloorFraction");
        R(CausalUnitEconomicsGovernance.DefaultStopRiskRoomCapFraction == 0.22m, "twoTier.StopRiskRoomCapFraction");
        R(CausalUnitEconomicsGovernance.DefaultStopRiskEquityCapFraction == 0.045m, "twoTier.StopRiskEquityCapFraction");
        R(CausalUnitEconomicsGovernance.DefaultStressWclRoomCapFraction == 0.55m, "twoTier.StressWclRoomCapFraction");
        R(CausalUnitEconomicsGovernance.DefaultStressWclEquityCapFraction == 0.150m, "twoTier.StressWclEquityCapFraction");
        R(ddThrottleConfig is not null && ddThrottleConfig.ThrottleStartDdFraction == 0.14d && ddThrottleConfig.ThrottleFullDdFraction == 0.24d &&
          ddThrottleConfig.MinWclCapMultiplier == 0.70m && ddThrottleConfig.MaxMinNetBpsAdditive == 1.5d &&
          ddThrottleConfig.MaxGrossToFrictionAdditive == 0.25d && ddThrottleConfig.RecoveryMinAdapterTrust == 0.0d, "ddThrottle");

        // SOFT_DEMOTED (causal unit-economics adapter)
        S(adapterConfig is not null, "adapterConfig");
        if (adapterConfig is not null)
        {
            S(adapterConfig.DecayLambda == 39.0d / 40.0d, "DecayLambda");
            S(adapterConfig.MinObservationsForDemote == 10.0d, "MinObservationsForDemote");
            S(adapterConfig.DemoteZ == 1.0d, "DemoteZ");
            S(adapterConfig.ReadmitMinMeanNetBps == 0.0d, "ReadmitMinMeanNetBps");
            S(adapterConfig.SpreadEwmaLambda == 47.0d / 48.0d, "SpreadEwmaLambda");
            S(adapterConfig.MaxSpreadToEwmaMultiple == 2.0d, "MaxSpreadToEwmaMultiple");
            S(adapterConfig.MaxFrictionToVolatilityRatio == 0.20d, "MaxFrictionToVolatilityRatio");
            S(adapterConfig.ObservationClipBps == 500.0d, "ObservationClipBps");
            S(adapterConfig.DemotedCooldownBarsH1 == 48, "DemotedCooldownBarsH1");
        }

        // XIX-A execution gate + family circuit breaker (min-volume hurdle)
        X(xixaConfig is not null, "xixaConfig");
        if (xixaConfig is not null)
        {
            X(xixaConfig.NormalGrossToFrictionMultiple == 1.60d, "NormalGrossToFrictionMultiple");
            X(xixaConfig.BreakerGrossToFrictionMultiple == 2.00d, "BreakerGrossToFrictionMultiple");
            X(xixaConfig.NormalMinNetEdgeBps == 2.0d, "NormalMinNetEdgeBps");
            X(xixaConfig.BreakerMinNetEdgeBps == 3.5d, "BreakerMinNetEdgeBps");
            X(xixaConfig.MinNetToWclRatio == 0.015m, "MinNetToWclRatio");
        }
        X(CleanSlateFamilyCircuitBreaker.WindowMs == 8L * 7L * 86_400_000L, "breaker.WindowMs");
        X(CleanSlateFamilyCircuitBreaker.TripLevel == -0.02d, "breaker.TripLevel");
        X(CleanSlateFamilyCircuitBreaker.RequiredScoreWhenTripped == 0.02d, "breaker.RequiredScoreWhenTripped");
        X(CleanSlateFamilyCircuitBreaker.LowerBoundZ == 1.645d, "breaker.LowerBoundZ");
        X(CleanSlateFamilyCircuitBreaker.MinimumCycles == 8, "breaker.MinimumCycles");

        return new ExpAbProtectionState(risk, soft, xixa, mis);
    }
}
