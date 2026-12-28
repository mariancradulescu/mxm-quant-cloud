// MXM Val 8 — Deterministic, Stateless, Dynamic-Capital Unit-Economics & Risk-Cap Governance.
//
// Design contract:
//  * Pure C# .NET 10 computation: zero LocalStorage, zero file I/O, zero DateTime.UtcNow,
//    zero Random, zero hardcoded symbols/dates/capital (300m never appears here).
//  * Arithmetic restricted to basic operations (+ - * /), strictly deterministic and fail-closed.
//  * Components covered:
//      - Component A (Core parity): Scale-invariant PassesExecutionUnitEconomicsGate (bps + NetEur/MinLotWclEur).
//      - Component C: Universal pre-allocator SinglePositionWclCap = min(0.20 * (E_t - F_t), 0.04 * E_t).
//      - Component D: Progressive DD-Throttle pre-allocator (Val 13: 14% -> 24% DD, MinWcl 0.70) preventing absorbing DD dead-zone.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;

namespace Mxm.Core.CleanSlate;

public sealed record ProgressiveDdThrottleConfig
{
    public double ThrottleStartDdFraction { get; init; } = 0.14d;
    public double ThrottleFullDdFraction { get; init; } = 0.24d;
    public decimal MinWclCapMultiplier { get; init; } = 0.70m;
    public double MaxMinNetBpsAdditive { get; init; } = 1.5d;
    public double MaxGrossToFrictionAdditive { get; init; } = 0.25d;
    public double RecoveryMinAdapterTrust { get; init; } = 0.0d;
}

public sealed record ProgressiveDdThrottleResult(
    double DrawdownFraction,
    decimal WclCapMultiplier,
    double MinNetBpsAdditive,
    double GrossToFrictionAdditive,
    double MinAdapterTrustMultiplier,
    bool IsThrottled,
    bool IsRecoveryMode,
    bool InputValid);

public sealed record ExecutionUnitEconomicsConfig
{
    public double NormalGrossToFrictionMultiple { get; init; } = 1.60d;
    public double BreakerGrossToFrictionMultiple { get; init; } = 2.00d;
    public double NormalMinNetEdgeBps { get; init; } = 2.0d;
    public double BreakerMinNetEdgeBps { get; init; } = 3.5d;
    public decimal MinNetToWclRatio { get; init; } = 0.015m;
}

public sealed record ExecutionUnitEconomicsInput(
    double ExpectedGrossEdgeBps,
    double TrueRoundTripCostBps,
    decimal GrossTotalEur,
    decimal TrueFrictionTotalEur,
    decimal MinLotWclEur,
    decimal ExecutionVolumeUnits,
    decimal MinVolumeUnits,
    bool IsBreakerMinVolume,
    ProgressiveDdThrottleResult? DdThrottle = null);


public sealed record TwoTierRiskCapConfig
{
    public decimal FloorFraction { get; init; } = CausalUnitEconomicsGovernance.DefaultFloorFraction;
    public decimal StopRiskRoomCapFraction { get; init; } = CausalUnitEconomicsGovernance.DefaultStopRiskRoomCapFraction;
    public decimal StopRiskEquityCapFraction { get; init; } = CausalUnitEconomicsGovernance.DefaultStopRiskEquityCapFraction;
    public decimal StressWclRoomCapFraction { get; init; } = CausalUnitEconomicsGovernance.DefaultStressWclRoomCapFraction;
    public decimal StressWclEquityCapFraction { get; init; } = CausalUnitEconomicsGovernance.DefaultStressWclEquityCapFraction;
}

public readonly record struct TwoTierRiskCaps(
    decimal StopRiskCapEur,
    decimal StressWclCapEur,
    bool Valid);

public static class CausalUnitEconomicsGovernance
{
    public const string RejectInvalidInput = "REJECT_XIXA_INVALID_INPUT";
    public const string RejectNormalHurdle = "REJECT_XIXA_UNIT_ECONOMICS_HURDLE";
    public const string RejectBreakerHurdle = "REJECT_BREAKER_MIN_VOLUME_XIXA_HURDLE";
    public const string RejectNetToWclRatio = "REJECT_XIXA_NET_TO_WCL_RATIO";
    public const string RejectSinglePositionWclCap = "REJECT_SINGLE_POSITION_WCL_CAP";
    public const string RejectTwoTierStopCap = "REJECT_TWO_TIER_STOP_RISK_CAP";
    public const string RejectTwoTierStressWclCap = "REJECT_TWO_TIER_STRESS_WCL_CAP";

    public const decimal DefaultFloorFraction = NativeContinuousRiskAllocator.AdmissionFloorFraction; // Wave 1A m1: derived F_t / Peak (0.72)
    public const decimal DefaultRoomCapFraction = 0.20m;
    public const decimal DefaultEquityCapFraction = 0.04m;
    public const decimal DefaultStopRiskRoomCapFraction = 0.22m;
    public const decimal DefaultStopRiskEquityCapFraction = 0.045m;
    public const decimal DefaultStressWclRoomCapFraction = 0.55m;
    public const decimal DefaultStressWclEquityCapFraction = 0.150m;
    /// <summary>Upper bound for double values converted to decimal (well below decimal.MaxValue ~7.9e28).</summary>
    public const double MaxSafeDecimalDouble = 1e24d;

    public static bool IsValidConfig(ProgressiveDdThrottleConfig? config)
    {
        if (config is null) return false;
        if (!double.IsFinite(config.ThrottleStartDdFraction) || config.ThrottleStartDdFraction <= 0d || config.ThrottleStartDdFraction >= 0.30d)
            return false;
        if (!double.IsFinite(config.ThrottleFullDdFraction) || config.ThrottleFullDdFraction <= config.ThrottleStartDdFraction || config.ThrottleFullDdFraction >= 0.30d)
            return false;
        if (config.MinWclCapMultiplier <= 0m || config.MinWclCapMultiplier > 1.0m)
            return false;
        if (!double.IsFinite(config.MaxMinNetBpsAdditive) || config.MaxMinNetBpsAdditive < 0d || config.MaxMinNetBpsAdditive > MaxSafeDecimalDouble)
            return false;
        if (!double.IsFinite(config.MaxGrossToFrictionAdditive) || config.MaxGrossToFrictionAdditive < 0d || config.MaxGrossToFrictionAdditive > MaxSafeDecimalDouble)
            return false;
        if (!double.IsFinite(config.RecoveryMinAdapterTrust) || config.RecoveryMinAdapterTrust < 0d || config.RecoveryMinAdapterTrust > 1d)
            return false;
        return true;
    }

    public static bool IsValidConfig(ExecutionUnitEconomicsConfig? config)
    {
        if (config is null) return false;
        if (!double.IsFinite(config.NormalGrossToFrictionMultiple) ||
            config.NormalGrossToFrictionMultiple < 1.0d ||
            config.NormalGrossToFrictionMultiple > MaxSafeDecimalDouble)
            return false;
        if (!double.IsFinite(config.BreakerGrossToFrictionMultiple) ||
            config.BreakerGrossToFrictionMultiple < config.NormalGrossToFrictionMultiple ||
            config.BreakerGrossToFrictionMultiple > MaxSafeDecimalDouble)
            return false;
        if (!double.IsFinite(config.NormalMinNetEdgeBps) ||
            config.NormalMinNetEdgeBps < 0d ||
            config.NormalMinNetEdgeBps > MaxSafeDecimalDouble)
            return false;
        if (!double.IsFinite(config.BreakerMinNetEdgeBps) ||
            config.BreakerMinNetEdgeBps < config.NormalMinNetEdgeBps ||
            config.BreakerMinNetEdgeBps > MaxSafeDecimalDouble)
            return false;
        if (config.MinNetToWclRatio < 0m)
            return false;
        return true;
    }

    public static bool IsValidDdThrottle(ProgressiveDdThrottleResult? throttle)
    {
        if (throttle is null) return true;
        if (!throttle.InputValid) return false;
        if (!double.IsFinite(throttle.DrawdownFraction) || throttle.DrawdownFraction < 0d)
            return false;
        if (throttle.WclCapMultiplier <= 0m || throttle.WclCapMultiplier > 1.0m)
            return false;
        if (!double.IsFinite(throttle.MinNetBpsAdditive) ||
            throttle.MinNetBpsAdditive < 0d ||
            throttle.MinNetBpsAdditive > MaxSafeDecimalDouble)
            return false;
        if (!double.IsFinite(throttle.GrossToFrictionAdditive) ||
            throttle.GrossToFrictionAdditive < 0d ||
            throttle.GrossToFrictionAdditive > MaxSafeDecimalDouble)
            return false;
        if (!double.IsFinite(throttle.MinAdapterTrustMultiplier) ||
            throttle.MinAdapterTrustMultiplier < 0d ||
            throttle.MinAdapterTrustMultiplier > 1.0d)
            return false;
        return true;
    }

    /// <summary>
    /// Component D: Progressive pre-allocator DD-Throttle (10% -> 18% DD) using strictly dynamic equity/peak.
    /// Monotonically tightens SinglePositionWclCap and raises unit-economics hurdles before reaching the absorbing DD dead-zone.
    /// </summary>
    public static ProgressiveDdThrottleResult ComputeProgressiveDdThrottle(
        decimal currentEquityEur,
        decimal peakEquityEur,
        ProgressiveDdThrottleConfig? config = null)
    {
        var cfg = config ?? new ProgressiveDdThrottleConfig();
        if (!IsValidConfig(cfg) || currentEquityEur <= 0m || peakEquityEur <= 0m)
        {
            return new ProgressiveDdThrottleResult(
                DrawdownFraction: 1.0d,
                WclCapMultiplier: 0m,
                MinNetBpsAdditive: 0d,
                GrossToFrictionAdditive: 0d,
                MinAdapterTrustMultiplier: 1.0d,
                IsThrottled: true,
                IsRecoveryMode: true,
                InputValid: false);
        }

        var effectivePeak = currentEquityEur > peakEquityEur ? currentEquityEur : peakEquityEur;
        var dd = (double)((effectivePeak - currentEquityEur) / effectivePeak);
        if (!double.IsFinite(dd) || dd < 0d) dd = 0d;

        if (dd <= cfg.ThrottleStartDdFraction)
        {
            return new ProgressiveDdThrottleResult(
                DrawdownFraction: dd,
                WclCapMultiplier: 1.0m,
                MinNetBpsAdditive: 0d,
                GrossToFrictionAdditive: 0d,
                MinAdapterTrustMultiplier: 0d,
                IsThrottled: false,
                IsRecoveryMode: false,
                InputValid: true);
        }

        var span = cfg.ThrottleFullDdFraction - cfg.ThrottleStartDdFraction;
        var progress = span > 0d ? (dd - cfg.ThrottleStartDdFraction) / span : 1.0d;
        if (progress > 1.0d) progress = 1.0d;
        if (progress < 0.0d) progress = 0.0d;

        var progressDec = (decimal)progress;
        var wclMult = 1.0m - progressDec * (1.0m - cfg.MinWclCapMultiplier);
        if (wclMult < cfg.MinWclCapMultiplier) wclMult = cfg.MinWclCapMultiplier;
        if (wclMult > 1.0m) wclMult = 1.0m;

        var netAdd = progress * cfg.MaxMinNetBpsAdditive;
        var kAdd = progress * cfg.MaxGrossToFrictionAdditive;
        var isRecovery = dd >= cfg.ThrottleFullDdFraction;

        return new ProgressiveDdThrottleResult(
            DrawdownFraction: dd,
            WclCapMultiplier: wclMult,
            MinNetBpsAdditive: netAdd,
            GrossToFrictionAdditive: kAdd,
            MinAdapterTrustMultiplier: isRecovery ? cfg.RecoveryMinAdapterTrust : 0d,
            IsThrottled: true,
            IsRecoveryMode: isRecovery,
            InputValid: true);
    }

    /// <summary>
    /// Component C: Universal pre-allocator risk cap per single position:
    /// SinglePositionWclCap = min(roomCapFraction * (E_t - F_t), equityCapFraction * E_t) * wclCapMultiplier,
    /// where F_t = floorFraction * max(PeakEquity, E_t). Strictly dynamic capital (zero hardcoded 300m).
    /// </summary>
    public static decimal ComputeSinglePositionWclCapEur(
        decimal currentEquityEur,
        decimal peakEquityEur,
        decimal floorFraction = DefaultFloorFraction,
        decimal roomCapFraction = DefaultRoomCapFraction,
        decimal equityCapFraction = DefaultEquityCapFraction,
        decimal wclCapMultiplier = 1.0m)
    {
        if (currentEquityEur <= 0m || peakEquityEur <= 0m) return 0m;
        if (floorFraction <= 0m || floorFraction >= 1.0m) return 0m;
        if (roomCapFraction <= 0m || roomCapFraction > 1.0m) return 0m;
        if (equityCapFraction <= 0m || equityCapFraction > 1.0m) return 0m;
        if (wclCapMultiplier <= 0m || wclCapMultiplier > 1.0m) return 0m;

        var effectivePeak = currentEquityEur > peakEquityEur ? currentEquityEur : peakEquityEur;
        var floorEur = floorFraction * effectivePeak;
        var roomEur = currentEquityEur - floorEur;
        if (roomEur <= 0m) return 0m;

        try
        {
            checked
            {
                var byRoom = roomCapFraction * roomEur;
                var byEquity = equityCapFraction * currentEquityEur;
                var baseCap = byRoom < byEquity ? byRoom : byEquity;
                var cap = baseCap * wclCapMultiplier;
                return cap > 0m ? cap : 0m;
            }
        }
        catch (OverflowException)
        {
            return 0m;
        }
    }

    /// <summary>
    /// R1-M1 Core parity helper: computes the exact per-unit Worst-Case Loss (EUR) using the identical
    /// EffectiveGapFraction and formula as NativeContinuousRiskAllocator.EffectiveWorstCaseLossPerUnit.
    /// Returns 0m fail-closed on invalid or overflowing inputs.
    /// </summary>
    public static decimal ComputeExactAllocatorWclPerUnitEur(
        ContinuousRiskConfig? riskConfig,
        string factor,
        string symbol,
        decimal referencePrice,
        decimal stopDistancePrice,
        decimal adverseSlippagePrice,
        decimal eurPerUnitPerPrice,
        decimal gapFractionQ99,
        bool canCrossClose,
        decimal entryCostPerUnitEur,
        decimal closeCostPerUnitEur)
    {
        if (riskConfig is null || string.IsNullOrWhiteSpace(factor) || string.IsNullOrWhiteSpace(symbol))
            return 0m;
        if (referencePrice <= 0m || stopDistancePrice <= 0m || adverseSlippagePrice < 0m ||
            eurPerUnitPerPrice <= 0m || gapFractionQ99 < 0m || entryCostPerUnitEur < 0m || closeCostPerUnitEur < 0m)
            return 0m;

        try
        {
            checked
            {
                // Wave 1A (E258): the single Core WCL kernel (no private copy of the allocator formula).
                var perUnit = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(riskConfig, factor, symbol, 1m, stopDistancePrice,
                    adverseSlippagePrice, referencePrice, eurPerUnitPerPrice, gapFractionQ99, canCrossClose, closeCostPerUnitEur, entryCostPerUnitEur);
                return perUnit > 0m ? perUnit : 0m;
            }
        }
        catch (OverflowException)
        {
            return 0m;
        }
    }

    /// <summary>
    /// R1-M1: Computes the maximum volume (quantized down to VolumeStepUnits) whose worst-case loss
    /// (volume * wclPerUnitEur) is strictly &lt;= singlePositionWclCapEur.
    /// Returns 0m fail-closed if even minVolumeUnits exceeds singlePositionWclCapEur or on invalid/overflowing inputs.
    /// </summary>
    public static decimal ComputeMaxVolumeForWclCap(
        decimal singlePositionWclCapEur,
        decimal wclPerUnitEur,
        decimal minVolumeUnits,
        decimal volumeStepUnits,
        decimal maxVolumeUnits)
    {
        if (singlePositionWclCapEur <= 0m || wclPerUnitEur <= 0m ||
            minVolumeUnits <= 0m || volumeStepUnits <= 0m || maxVolumeUnits < minVolumeUnits)
            return 0m;

        try
        {
            checked
            {
                if (wclPerUnitEur * minVolumeUnits > singlePositionWclCapEur)
                    return 0m;

                var rawMax = singlePositionWclCapEur / wclPerUnitEur;
                if (rawMax < minVolumeUnits)
                    return 0m;

                var bounded = rawMax < maxVolumeUnits ? rawMax : maxVolumeUnits;
                var steps = Math.Floor((bounded - minVolumeUnits) / volumeStepUnits);
                if (steps < 0m)
                    return 0m;

                var capped = minVolumeUnits + steps * volumeStepUnits;
                while (capped >= minVolumeUnits && capped * wclPerUnitEur > singlePositionWclCapEur)
                    capped -= volumeStepUnits;

                return capped >= minVolumeUnits ? capped : 0m;
            }
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException)
        {
            return 0m;
        }
    }

    /// <summary>
    /// Component A (Core parity): Scale-invariant execution-level XIX-A unit-economics gate.
    /// Replaces the absolute EUR threshold (0.05 EUR) with dimensionless bps &amp; risk-normalized checks:
    ///   1. ExpectedGrossEdgeBps >= K * TrueRoundTripCostBps
    ///   2. ExpectedNetEdgeBps >= MinNetEdgeBps (with progressive DD-throttle additive)
    ///   3. ExpectedNetPerMinLotEur / MinLotWclEur >= MinNetToWclRatio (scale-invariant across account/notional sizes)
    /// </summary>
    public static bool PassesExecutionUnitEconomicsGate(
        ExecutionUnitEconomicsInput? input,
        ExecutionUnitEconomicsConfig? config,
        out string rejectReason)
    {
        var cfg = config ?? new ExecutionUnitEconomicsConfig();
        if (input is null || !IsValidConfig(cfg))
        {
            rejectReason = RejectInvalidInput;
            return false;
        }

        // R1-m1: validate all DdThrottle fields fail-closed (even if caller fabricated InputValid = true).
        if (!IsValidDdThrottle(input.DdThrottle))
        {
            rejectReason = RejectInvalidInput;
            return false;
        }

        if (!double.IsFinite(input.ExpectedGrossEdgeBps) ||
            !double.IsFinite(input.TrueRoundTripCostBps) ||
            input.ExpectedGrossEdgeBps <= 0d ||
            input.TrueRoundTripCostBps <= 0d ||
            input.GrossTotalEur <= 0m ||
            input.TrueFrictionTotalEur <= 0m ||
            input.MinLotWclEur <= 0m ||
            input.ExecutionVolumeUnits <= 0m ||
            input.MinVolumeUnits <= 0m)
        {
            rejectReason = RejectInvalidInput;
            return false;
        }

        var kAdd = input.DdThrottle?.GrossToFrictionAdditive ?? 0d;
        var netBpsAdd = input.DdThrottle?.MinNetBpsAdditive ?? 0d;

        var requiredK = (input.IsBreakerMinVolume ? cfg.BreakerGrossToFrictionMultiple : cfg.NormalGrossToFrictionMultiple) + kAdd;
        var requiredMinNetBps = (input.IsBreakerMinVolume ? cfg.BreakerMinNetEdgeBps : cfg.NormalMinNetEdgeBps) + netBpsAdd;

        if (!double.IsFinite(requiredK) || requiredK < 1.0d || requiredK > MaxSafeDecimalDouble ||
            !double.IsFinite(requiredMinNetBps) || requiredMinNetBps < 0d || requiredMinNetBps > MaxSafeDecimalDouble)
        {
            rejectReason = RejectInvalidInput;
            return false;
        }

        var expectedNetBps = input.ExpectedGrossEdgeBps - input.TrueRoundTripCostBps;
        var requiredGrossBps = requiredK * input.TrueRoundTripCostBps;
        if (!double.IsFinite(expectedNetBps) || !double.IsFinite(requiredGrossBps))
        {
            rejectReason = RejectInvalidInput;
            return false;
        }

        if (input.ExpectedGrossEdgeBps < requiredGrossBps ||
            expectedNetBps < requiredMinNetBps)
        {
            rejectReason = input.IsBreakerMinVolume ? RejectBreakerHurdle : RejectNormalHurdle;
            return false;
        }

        // R1-m1: protect all decimal casts & arithmetic against OverflowException / DivideByZeroException (fail-closed).
        try
        {
            checked
            {
                var requiredKDec = (decimal)requiredK;
                var netTotalEur = input.GrossTotalEur - input.TrueFrictionTotalEur;
                if (netTotalEur <= 0m || input.GrossTotalEur < requiredKDec * input.TrueFrictionTotalEur)
                {
                    rejectReason = input.IsBreakerMinVolume ? RejectBreakerHurdle : RejectNormalHurdle;
                    return false;
                }

                // Scale-invariant net-edge-to-min-lot-WCL ratio:
                // Normalize ExpectedNetEur to 1 min-lot so execution volume scaling never masks poor per-lot risk economics.
                var netPerMinLotEur = netTotalEur * (input.MinVolumeUnits / input.ExecutionVolumeUnits);
                var netToWclRatio = netPerMinLotEur / input.MinLotWclEur;
                if (netToWclRatio < cfg.MinNetToWclRatio)
                {
                    rejectReason = RejectNetToWclRatio;
                    return false;
                }
            }
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException)
        {
            rejectReason = RejectInvalidInput;
            return false;
        }

        rejectReason = string.Empty;
        return true;
    }

    /// <summary>
    /// Val 9: Validates Two-Tier Pre-Allocator Risk Cap configuration fail-closed.
    /// </summary>
    public static bool IsValidConfig(TwoTierRiskCapConfig? config)
    {
        if (config is null) return false;
        if (config.FloorFraction <= 0m || config.FloorFraction >= 1.0m) return false;
        if (config.StopRiskRoomCapFraction <= 0m || config.StopRiskRoomCapFraction > 1.0m) return false;
        if (config.StopRiskEquityCapFraction <= 0m || config.StopRiskEquityCapFraction > 1.0m) return false;
        if (config.StressWclRoomCapFraction <= 0m || config.StressWclRoomCapFraction > 1.0m) return false;
        if (config.StressWclEquityCapFraction <= 0m || config.StressWclEquityCapFraction > 1.0m) return false;
        if (config.StopRiskRoomCapFraction > config.StressWclRoomCapFraction) return false;
        if (config.StopRiskEquityCapFraction > config.StressWclEquityCapFraction) return false;
        return true;
    }

    /// <summary>
    /// Val 9 Two-Tier Pre-Allocator Risk Caps (strictly dynamic capital, zero hardcoded 300m):
    ///   Tier 1 (Normal Stop-Loss Risk Cap):  min(0.15 * (E_t - F_t), 0.035 * E_t) * m_DD
    ///   Tier 2 (Total Stress-WCL Cap):       min(0.45 * (E_t - F_t), 0.125 * E_t) * m_DD
    /// </summary>
    public static TwoTierRiskCaps ComputeTwoTierRiskCaps(
        decimal currentEquityEur,
        decimal peakEquityEur,
        decimal wclCapMultiplier = 1.0m,
        TwoTierRiskCapConfig? config = null)
    {
        var cfg = config ?? new TwoTierRiskCapConfig();
        if (!IsValidConfig(cfg) || currentEquityEur <= 0m || peakEquityEur <= 0m ||
            wclCapMultiplier <= 0m || wclCapMultiplier > 1.0m)
        {
            return new TwoTierRiskCaps(0m, 0m, false);
        }

        var stopCap = ComputeSinglePositionWclCapEur(
            currentEquityEur, peakEquityEur, cfg.FloorFraction,
            cfg.StopRiskRoomCapFraction, cfg.StopRiskEquityCapFraction, wclCapMultiplier);
        var stressCap = ComputeSinglePositionWclCapEur(
            currentEquityEur, peakEquityEur, cfg.FloorFraction,
            cfg.StressWclRoomCapFraction, cfg.StressWclEquityCapFraction, wclCapMultiplier);

        if (stopCap <= 0m || stressCap <= 0m || stopCap > stressCap)
            return new TwoTierRiskCaps(0m, 0m, false);

        return new TwoTierRiskCaps(stopCap, stressCap, true);
    }

    /// <summary>
    /// Val 9 Tier 1 helper: computes exact per-unit Normal Stop-Loss Risk (EUR) without EffectiveGapFraction:
    /// (stopDistancePrice + adverseSlippagePrice + spreadPrice) * eurPerUnitPerPrice + entryCostPerUnitEur + closeCostPerUnitEur.
    /// Returns 0m fail-closed on invalid or overflowing inputs.
    /// </summary>
    public static decimal ComputeExactStopOnlyWclPerUnitEur(
        decimal stopDistancePrice,
        decimal adverseSlippagePrice,
        decimal eurPerUnitPerPrice,
        decimal entryCostPerUnitEur,
        decimal closeCostPerUnitEur,
        decimal spreadPrice = 0m)
    {
        if (stopDistancePrice <= 0m || adverseSlippagePrice < 0m || spreadPrice < 0m ||
            eurPerUnitPerPrice <= 0m || entryCostPerUnitEur < 0m || closeCostPerUnitEur < 0m)
            return 0m;

        try
        {
            checked
            {
                var perUnit = (stopDistancePrice + adverseSlippagePrice + spreadPrice) * eurPerUnitPerPrice
                              + closeCostPerUnitEur + entryCostPerUnitEur;
                return perUnit > 0m ? perUnit : 0m;
            }
        }
        catch (OverflowException)
        {
            return 0m;
        }
    }

    /// <summary>
    /// Val 9 Two-Tier Volume Capper: computes the maximum volume (quantized down to VolumeStepUnits)
    /// that simultaneously satisfies Tier 1 (StopRisk &lt;= StopRiskCapEur) AND Tier 2 (TotalStressWCL &lt;= StressWclCapEur).
    /// Returns (0m, RejectReason) fail-closed if even minVolumeUnits violates either tier.
    /// </summary>
    public static (decimal CapMaxUnits, string RejectReason) ComputeMaxVolumeForTwoTierCaps(
        TwoTierRiskCaps caps,
        decimal stopOnlyWclPerUnitEur,
        decimal totalStressWclPerUnitEur,
        decimal minVolumeUnits,
        decimal volumeStepUnits,
        decimal maxVolumeUnits)
    {
        if (!caps.Valid || caps.StopRiskCapEur <= 0m || caps.StressWclCapEur <= 0m ||
            stopOnlyWclPerUnitEur <= 0m || totalStressWclPerUnitEur <= 0m ||
            minVolumeUnits <= 0m || volumeStepUnits <= 0m || maxVolumeUnits < minVolumeUnits)
        {
            return (0m, RejectInvalidInput);
        }

        var maxByStop = ComputeMaxVolumeForWclCap(
            caps.StopRiskCapEur, stopOnlyWclPerUnitEur, minVolumeUnits, volumeStepUnits, maxVolumeUnits);
        if (maxByStop < minVolumeUnits)
            return (0m, RejectTwoTierStopCap);

        var maxByStress = ComputeMaxVolumeForWclCap(
            caps.StressWclCapEur, totalStressWclPerUnitEur, minVolumeUnits, volumeStepUnits, maxVolumeUnits);
        if (maxByStress < minVolumeUnits)
            return (0m, RejectTwoTierStressWclCap);

        return (maxByStop < maxByStress ? maxByStop : maxByStress, string.Empty);
    }

    /// <summary>
    /// Val 9 Post-Allocator Fail-Closed Guard on BOTH tiers:
    /// guarantees zero multi-lot or non-linear-commission bypass of Tier 1 (StopRiskCap) or Tier 2 (StressWclCap),
    /// both under normal operation and under DD-Throttle.
    /// </summary>
    public static bool PassesPostAllocatorTwoTierGuard(
        TwoTierRiskCaps caps,
        decimal executedVolumeUnits,
        decimal stopOnlyWclPerUnitEur,
        decimal allocatorWorstCaseNewEur,
        out string rejectReason)
    {
        if (!caps.Valid || caps.StopRiskCapEur <= 0m || caps.StressWclCapEur <= 0m ||
            executedVolumeUnits <= 0m || stopOnlyWclPerUnitEur <= 0m || allocatorWorstCaseNewEur <= 0m)
        {
            rejectReason = RejectInvalidInput;
            return false;
        }

        try
        {
            checked
            {
                var stopRiskTotalEur = stopOnlyWclPerUnitEur * executedVolumeUnits;
                if (stopRiskTotalEur > caps.StopRiskCapEur)
                {
                    rejectReason = RejectTwoTierStopCap;
                    return false;
                }

                if (allocatorWorstCaseNewEur > caps.StressWclCapEur)
                {
                    rejectReason = RejectTwoTierStressWclCap;
                    return false;
                }
            }
        }
        catch (OverflowException)
        {
            rejectReason = RejectInvalidInput;
            return false;
        }

        rejectReason = string.Empty;
        return true;
    }
}
