// MXM P0.2: Pure Deterministic Contract Terms Validation Authority (ZERO broker SDK dependencies).
// Shared across Mxm.Core, Mxm.Replay, and Mxm.Cloud (CloudContractTermsResolver).
// Strictly fail-closed on ANY missing, zero, negative, or FX-mismatched contractual field.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record CloudResolvedContractTerms(
    string Symbol,
    string QuoteAsset,
    decimal Bid,
    decimal Ask,
    decimal Mid,
    decimal EurPerUnitPerPrice,
    decimal TickSize,
    decimal TickValueEur,
    decimal PipSize,
    int Digits,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal MaxVolumeUnits,
    decimal MarginPerUnitEur,
    decimal EntryCostPerUnitEur,
    decimal CloseCostPerUnitEur,
    decimal MinimumCommissionEur,
    decimal PnlConversionFeeRate,
    decimal SwapLongPerDayPerUnitEur,
    decimal SwapShortPerDayPerUnitEur,
    decimal WorstCaseSwapCostPerDayPerUnitEur,
    int SwapCalculationTypeCode,
    DayOfWeek? Swap3DaysRollover,
    decimal AdverseSlippagePrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    bool MarketIsOpened,
    double CostBps,
    decimal AccountPreciseLeverage,
    IReadOnlyList<DynamicLeverageTierSpec> DynamicLeverageTiers);

public sealed record CloudContractTermsRawInput(
    string Symbol,
    string QuoteAsset,
    string AccountCurrency,
    decimal Bid,
    decimal Ask,
    decimal AssetConverterQuoteToEur,
    decimal TickSize,
    decimal TickValueEur,
    decimal PipSize,
    int Digits,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal MaxVolumeUnits,
    decimal EstimatedBuyMarginForMinVolEur,
    decimal EstimatedSellMarginForMinVolEur,
    decimal CommissionPerSidePerUnitEur,
    decimal MinimumCommissionEur,
    decimal PnlConversionFeeRate,
    decimal SwapLongPerDayPerUnitEur,
    decimal SwapShortPerDayPerUnitEur,
    int SwapCalculationTypeCode,
    DayOfWeek? Swap3DaysRollover,
    bool MarketIsOpened,
    bool CanCrossClose,
    decimal GapFractionQ99,
    decimal AccountPreciseLeverage,
    IReadOnlyList<DynamicLeverageTierSpec>? DynamicLeverageTiers = null);

public static class CloudContractTermsValidator
{
    public const decimal MaxQuoteToEurCrossCheckRelativeDiff = 0.03m;

    public static bool TryValidateAndBuild(
        CloudContractTermsRawInput? input,
        out CloudResolvedContractTerms? resolved,
        out string? failureReason)
    {
        resolved = null;
        failureReason = null;

        if (input is null)
        {
            failureReason = "CONTRACT_TERMS_INPUT_NULL";
            return false;
        }
        if (string.IsNullOrWhiteSpace(input.Symbol))
        {
            failureReason = "CONTRACT_TERMS_BLANK_SYMBOL";
            return false;
        }
        if (string.IsNullOrWhiteSpace(input.QuoteAsset))
        {
            failureReason = $"CONTRACT_TERMS_BLANK_QUOTE_ASSET:{input.Symbol}";
            return false;
        }
        if (!string.Equals(input.AccountCurrency?.Trim(), "EUR", StringComparison.OrdinalIgnoreCase))
        {
            failureReason = $"CONTRACT_TERMS_NON_EUR_ACCOUNT:{input.AccountCurrency ?? "NULL"}";
            return false;
        }
        if (input.Bid <= 0m || input.Ask < input.Bid)
        {
            failureReason = $"CONTRACT_TERMS_INVALID_BID_ASK:{input.Symbol}";
            return false;
        }
        if (input.AssetConverterQuoteToEur <= 0m)
        {
            failureReason = $"CONTRACT_TERMS_INVALID_FX_TO_EUR:{input.Symbol}";
            return false;
        }
        if (input.TickSize <= 0m || input.TickValueEur <= 0m || input.PipSize <= 0m || input.Digits < 0 || input.Digits > 18)
        {
            failureReason = $"CONTRACT_TERMS_INVALID_TICK_SPEC:{input.Symbol}";
            return false;
        }

        decimal impliedQuoteToEur;
        try
        {
            impliedQuoteToEur = checked(input.TickValueEur / input.TickSize);
        }
        catch (OverflowException)
        {
            failureReason = $"CONTRACT_TERMS_TICK_RATIO_OVERFLOW:{input.Symbol}";
            return false;
        }

        if (impliedQuoteToEur <= 0m)
        {
            failureReason = $"CONTRACT_TERMS_NON_POSITIVE_TICK_RATIO:{input.Symbol}";
            return false;
        }

        var relDiff = Math.Abs(input.AssetConverterQuoteToEur - impliedQuoteToEur) /
                      Math.Max(input.AssetConverterQuoteToEur, impliedQuoteToEur);
        if (relDiff > MaxQuoteToEurCrossCheckRelativeDiff)
        {
            failureReason = $"CONTRACT_TERMS_FX_MULTIPLIER_MISMATCH:{input.Symbol}";
            return false;
        }

        if (input.MinVolumeUnits <= 0m || input.VolumeStepUnits <= 0m || input.MaxVolumeUnits < input.MinVolumeUnits)
        {
            failureReason = $"CONTRACT_TERMS_INVALID_VOLUME_SPEC:{input.Symbol}";
            return false;
        }
        if (input.EstimatedBuyMarginForMinVolEur <= 0m || input.EstimatedSellMarginForMinVolEur <= 0m)
        {
            failureReason = $"CONTRACT_TERMS_INVALID_ESTIMATED_MARGIN:{input.Symbol}";
            return false;
        }
        if (input.CommissionPerSidePerUnitEur < 0m || input.MinimumCommissionEur < 0m || input.PnlConversionFeeRate < 0m)
        {
            failureReason = $"CONTRACT_TERMS_NEGATIVE_FEE:{input.Symbol}";
            return false;
        }
        if (input.SwapCalculationTypeCode is not (0 or 1 or 2))
        {
            failureReason = $"CONTRACT_TERMS_UNSUPPORTED_SWAP_TYPE:{input.Symbol}:{input.SwapCalculationTypeCode}";
            return false;
        }
        if (input.AccountPreciseLeverage <= 0m)
        {
            failureReason = $"CONTRACT_TERMS_INVALID_ACCOUNT_LEVERAGE:{input.Symbol}";
            return false;
        }
        if (input.GapFractionQ99 < 0m || (input.CanCrossClose && input.GapFractionQ99 <= 0m))
        {
            failureReason = $"CONTRACT_TERMS_INVALID_GAP_RESERVE:{input.Symbol}";
            return false;
        }

        try
        {
            var mid = checked((input.Bid + input.Ask) / 2m);
            var spread = checked(input.Ask - input.Bid);
            var conservativeMinMargin = Math.Max(input.EstimatedBuyMarginForMinVolEur, input.EstimatedSellMarginForMinVolEur);
            var marginPerUnitEur = checked(conservativeMinMargin / input.MinVolumeUnits);
            if (marginPerUnitEur <= 0m)
            {
                failureReason = $"CONTRACT_TERMS_NON_POSITIVE_MARGIN_PER_UNIT:{input.Symbol}";
                return false;
            }

            var minSlipByPrice = checked(ContinuousRiskConfig.Canonical.MinAdverseSlippageFractionOfPrice * mid);
            var adverseSlippagePrice = Math.Max(input.TickSize, Math.Max(spread, minSlipByPrice));
            if (adverseSlippagePrice <= 0m)
            {
                failureReason = $"CONTRACT_TERMS_NON_POSITIVE_SLIPPAGE:{input.Symbol}";
                return false;
            }

            var notionalPerUnitEur = checked(mid * input.AssetConverterQuoteToEur);
            if (notionalPerUnitEur <= 0m)
            {
                failureReason = $"CONTRACT_TERMS_NON_POSITIVE_NOTIONAL:{input.Symbol}";
                return false;
            }
            // R1-M3: PnlConversionFeeRate applies ONLY to realized PnL, NEVER to 100% of trade notional.
            // CostBps reflects true entry+exit notional transaction cost (spread + 2-sided commission).
            var roundTripCostPerUnitEur = checked(
                spread * input.AssetConverterQuoteToEur +
                2m * input.CommissionPerSidePerUnitEur);
            var costBps = (double)(roundTripCostPerUnitEur / notionalPerUnitEur * 10_000m);
            if (!double.IsFinite(costBps) || costBps < 0d)
            {
                failureReason = $"CONTRACT_TERMS_INVALID_COST_BPS:{input.Symbol}";
                return false;
            }

            var longDebit = input.SwapLongPerDayPerUnitEur < 0m ? -input.SwapLongPerDayPerUnitEur : 0m;
            var shortDebit = input.SwapShortPerDayPerUnitEur < 0m ? -input.SwapShortPerDayPerUnitEur : 0m;
            var worstSwapCost = Math.Max(longDebit, shortDebit);

            var tiers = input.DynamicLeverageTiers ?? Array.Empty<DynamicLeverageTierSpec>();
            var seenThresholds = new HashSet<decimal>();
            for (var i = 0; i < tiers.Count; i++)
            {
                if (tiers[i] is null || tiers[i].VolumeThresholdEur <= 0m || tiers[i].Leverage <= 0m)
                {
                    failureReason = $"CONTRACT_TERMS_INVALID_DYNAMIC_LEVERAGE_TIER:{input.Symbol}";
                    return false;
                }
                if (!seenThresholds.Add(tiers[i].VolumeThresholdEur))
                {
                    failureReason = $"CONTRACT_TERMS_DUPLICATE_DYNAMIC_LEVERAGE_TIER:{input.Symbol}";
                    return false;
                }
            }

            resolved = new CloudResolvedContractTerms(
                Symbol: input.Symbol.Trim(),
                QuoteAsset: input.QuoteAsset.Trim(),
                Bid: input.Bid,
                Ask: input.Ask,
                Mid: mid,
                EurPerUnitPerPrice: input.AssetConverterQuoteToEur,
                TickSize: input.TickSize,
                TickValueEur: input.TickValueEur,
                PipSize: input.PipSize,
                Digits: input.Digits,
                MinVolumeUnits: input.MinVolumeUnits,
                VolumeStepUnits: input.VolumeStepUnits,
                MaxVolumeUnits: input.MaxVolumeUnits,
                MarginPerUnitEur: marginPerUnitEur,
                EntryCostPerUnitEur: input.CommissionPerSidePerUnitEur,
                CloseCostPerUnitEur: input.CommissionPerSidePerUnitEur,
                MinimumCommissionEur: input.MinimumCommissionEur,
                PnlConversionFeeRate: input.PnlConversionFeeRate,
                SwapLongPerDayPerUnitEur: input.SwapLongPerDayPerUnitEur,
                SwapShortPerDayPerUnitEur: input.SwapShortPerDayPerUnitEur,
                WorstCaseSwapCostPerDayPerUnitEur: worstSwapCost,
                SwapCalculationTypeCode: input.SwapCalculationTypeCode,
                Swap3DaysRollover: input.Swap3DaysRollover,
                AdverseSlippagePrice: adverseSlippagePrice,
                GapFractionQ99: input.GapFractionQ99,
                CanCrossClose: input.CanCrossClose,
                MarketIsOpened: input.MarketIsOpened,
                CostBps: costBps,
                AccountPreciseLeverage: input.AccountPreciseLeverage,
                DynamicLeverageTiers: tiers);
            return true;
        }
        catch (OverflowException)
        {
            failureReason = $"CONTRACT_TERMS_OVERFLOW:{input.Symbol}";
            return false;
        }
    }

    /// <summary>
    /// Pure deterministic 2-hop FX quote resolver via USD (Quote -> USD -> AccountCurrency) for R2-m2.
    /// Fails closed if either hop is unavailable or non-positive.
    /// </summary>
    public static bool TryResolveTwoHopUsdRate(
        string? quoteAsset,
        string? accountCurrency,
        Func<string, decimal?> midPriceResolver,
        out decimal rate)
    {
        rate = 0m;
        if (string.IsNullOrWhiteSpace(quoteAsset) || string.IsNullOrWhiteSpace(accountCurrency) || midPriceResolver is null)
            return false;

        var q = quoteAsset.Trim().ToUpperInvariant();
        var acct = accountCurrency.Trim().ToUpperInvariant();
        if (string.Equals(q, acct, StringComparison.Ordinal))
        {
            rate = 1m;
            return true;
        }
        if (string.Equals(q, "USD", StringComparison.Ordinal) || string.Equals(acct, "USD", StringComparison.Ordinal))
            return false;

        decimal leg1;
        var qUsd = midPriceResolver(q + "USD");
        if (qUsd.HasValue && qUsd.Value > 0m)
        {
            leg1 = qUsd.Value;
        }
        else
        {
            var usdQ = midPriceResolver("USD" + q);
            if (!usdQ.HasValue || usdQ.Value <= 0m)
                return false;
            leg1 = 1m / usdQ.Value;
        }

        decimal leg2;
        var usdAcct = midPriceResolver("USD" + acct);
        if (usdAcct.HasValue && usdAcct.Value > 0m)
        {
            leg2 = usdAcct.Value;
        }
        else
        {
            var acctUsd = midPriceResolver(acct + "USD");
            if (!acctUsd.HasValue || acctUsd.Value <= 0m)
                return false;
            leg2 = 1m / acctUsd.Value;
        }

        try
        {
            rate = checked(leg1 * leg2);
            return rate > 0m;
        }
        catch (OverflowException)
        {
            rate = 0m;
            return false;
        }
    }
}
