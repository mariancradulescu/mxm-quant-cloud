// MXM Val 13: explicit legacy governance configurations pinned ONLY by pre-Val-13 checks that verify
// Val 8 / Val 9 numeric invariants (10% -> 20% DD throttle, MinWcl 0.50; TwoTier 0.15/0.035, 0.45/0.125).
// Production defaults moved to Val 13 (14% -> 24%, MinWcl 0.70; TwoTier 0.22/0.045, 0.55/0.150); every legacy
// assertion is preserved bit-for-bit against its original parameters, none is weakened.
#nullable enable
using Mxm.Core.CleanSlate;

internal static class LegacyGovernanceConfigs
{
    internal static readonly ProgressiveDdThrottleConfig Val8DdThrottle = new()
    {
        ThrottleStartDdFraction = 0.10d,
        ThrottleFullDdFraction = 0.20d,
        MinWclCapMultiplier = 0.50m,
    };

    internal static readonly TwoTierRiskCapConfig Val9TwoTier = new()
    {
        StopRiskRoomCapFraction = 0.15m,
        StopRiskEquityCapFraction = 0.035m,
        StressWclRoomCapFraction = 0.45m,
        StressWclEquityCapFraction = 0.125m,
    };

    /// <summary>
    /// Val 12 CausalCompactAlpha decision/estimator parameters (horizons {12,16,24,48}, LcbZ 0.65, MinEffectiveObs 15,
    /// tau 180, lambda0 20, MinAbsScore 0.50, 16h stop anchor 1.15 sigma in [0.0020, 0.0200], unpooled per-horizon heads).
    /// The Val 13 pure time-series factor set (xs_rel_strength_24h removed, MinHistoryBarsForFeatures = 241) is NOT
    /// revertible by config; only the estimator/decision/stop parameters are pinned here.
    /// </summary>
    internal static readonly CausalCompactAlphaConfig Val12CompactAlpha = new()
    {
        HorizonsHours = new[] { 12, 16, 24, 48 },
        EffectiveTauCycles = 180.0d,
        PriorLambda0 = 20.0d,
        MinAbsCompositeScore = 0.50d,
        LcbZ = 0.65d,
        MinEffectiveObsForLive = 15.0d,
        StopVolatilityMultiple = 1.15d,
        MaxStopHorizonRefHours = 16,
        MinStopFraction = 0.0020d,
        MaxStopFraction = 0.0200d,
        PoolHorizonsPerAssetClass = false,
    };
}
