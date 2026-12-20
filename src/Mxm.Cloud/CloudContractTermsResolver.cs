// MXM P0.2: Unified Authentic cTrader.Automate 1.0.21 Contract Terms Resolver.
// Compiled unconditionally into the default .algo (NOT behind #if MXM_OPERATIONAL_RECOVERY).
#nullable enable
using System;
using System.Collections.Generic;
using cAlgo.API;
using cAlgo.API.Internals;
using Mxm.Core.CleanSlate;

namespace Mxm.Cloud;

public static class CloudContractTermsResolver
{
    /// <summary>
    /// Threshold before market close within which a position is conservatively flagged CanCrossClose = true.
    /// </summary>
    private static readonly TimeSpan CloseProximityThreshold = TimeSpan.FromHours(2);

    /// <summary>
    /// Resolves authentic contractual terms for a cTrader Symbol using ONLY cTrader.Automate 1.0.21 APIs.
    /// Fails closed on any missing/invalid broker field (never fabricates 0m/1m/0.005m fallbacks).
    /// </summary>
    public static bool TryResolve(
        Symbol? sym,
        IAccount? account,
        IAssetConverter? assetConverter,
        decimal gapFractionQ99,
        out CloudResolvedContractTerms? resolved,
        out string? failureReason,
        Symbols? symbols = null)
    {
        resolved = null;
        failureReason = null;

        if (sym is null)
        {
            failureReason = "CONTRACT_TERMS_SYMBOL_NULL";
            return false;
        }
        if (account is null || account.Asset is null)
        {
            failureReason = $"CONTRACT_TERMS_ACCOUNT_NULL:{sym.Name}";
            return false;
        }
        if (assetConverter is null)
        {
            failureReason = $"CONTRACT_TERMS_ASSET_CONVERTER_NULL:{sym.Name}";
            return false;
        }
        if (sym.QuoteAsset is null)
        {
            failureReason = $"CONTRACT_TERMS_QUOTE_ASSET_NULL:{sym.Name}";
            return false;
        }

        if (!TryFinitePositiveDecimal(sym.Bid, out var bid) ||
            !TryFinitePositiveDecimal(sym.Ask, out var ask) ||
            ask < bid)
        {
            failureReason = $"CONTRACT_TERMS_INVALID_QUOTES:{sym.Name}";
            return false;
        }

        if (!TryFinitePositiveDecimal(sym.TickSize, out var tickSize) ||
            !TryFinitePositiveDecimal(sym.TickValue, out var tickValueEur) ||
            !TryFinitePositiveDecimal(sym.PipSize, out var pipSize))
        {
            failureReason = $"CONTRACT_TERMS_INVALID_TICK_INFO:{sym.Name}";
            return false;
        }

        if (!TryFinitePositiveDecimal(sym.VolumeInUnitsMin, out var minVol) ||
            !TryFinitePositiveDecimal(sym.VolumeInUnitsStep, out var stepVol) ||
            !TryFinitePositiveDecimal(sym.VolumeInUnitsMax, out var maxVol))
        {
            failureReason = $"CONTRACT_TERMS_INVALID_VOLUME_INFO:{sym.Name}";
            return false;
        }

        if (!TryFinitePositiveDecimal(account.PreciseLeverage, out var preciseLev))
        {
            failureReason = $"CONTRACT_TERMS_INVALID_PRECISE_LEVERAGE:{sym.Name}";
            return false;
        }

        decimal quoteToEur;
        if (string.Equals(sym.QuoteAsset.Name, account.Asset.Name, StringComparison.OrdinalIgnoreCase))
        {
            quoteToEur = 1m;
        }
        else
        {
            var conv = assetConverter.Convert(1d, sym.QuoteAsset, account.Asset);
            if (!TryFinitePositiveDecimal(conv, out quoteToEur))
            {
                if (!TryResolveTwoHopUsdRate(sym.QuoteAsset.Name, account.Asset.Name, symbols, out quoteToEur))
                {
                    failureReason = $"CONTRACT_TERMS_QUOTE_TO_EUR_UNAVAILABLE:{sym.Name}";
                    return false;
                }
            }
        }

        var rawBuyMargin = sym.GetEstimatedMargin(TradeType.Buy, sym.VolumeInUnitsMin);
        var rawSellMargin = sym.GetEstimatedMargin(TradeType.Sell, sym.VolumeInUnitsMin);
        if (!TryFinitePositiveDecimal(rawBuyMargin, out var buyMarginEur) ||
            !TryFinitePositiveDecimal(rawSellMargin, out var sellMarginEur))
        {
            failureReason = $"CONTRACT_TERMS_ESTIMATED_MARGIN_UNAVAILABLE:{sym.Name}";
            return false;
        }

        if (!TryComputeCommissionPerUnitEur(sym, account, assetConverter, (bid + ask) / 2m, quoteToEur, out var commPerUnitEur, out var commErr))
        {
            failureReason = commErr;
            return false;
        }

        if (!TryComputeMinCommissionEur(sym, account, assetConverter, out var minCommEur, out var minCommErr))
        {
            failureReason = minCommErr;
            return false;
        }

        if (!double.IsFinite(sym.PnLConversionFeeRate) || sym.PnLConversionFeeRate < 0d)
        {
            failureReason = $"CONTRACT_TERMS_INVALID_PNL_CONVERSION_FEE:{sym.Name}";
            return false;
        }
        var pnlConvFeeRate = (decimal)sym.PnLConversionFeeRate;

        int swapTypeCode = sym.SwapCalculationType switch
        {
            SymbolSwapCalculationType.Pips => 0,
            SymbolSwapCalculationType.Percentage => 1,
            SymbolSwapCalculationType.Points => 2,
            _ => -1,
        };
        if (swapTypeCode < 0 || !double.IsFinite(sym.SwapLong) || !double.IsFinite(sym.SwapShort))
        {
            failureReason = $"CONTRACT_TERMS_INVALID_SWAP_SPEC:{sym.Name}";
            return false;
        }

        var swapLongPerUnitEur = ComputeSwapPerDayPerUnitEur(swapTypeCode, (decimal)sym.SwapLong, bid, pipSize, tickSize, quoteToEur);
        var swapShortPerUnitEur = ComputeSwapPerDayPerUnitEur(swapTypeCode, (decimal)sym.SwapShort, bid, pipSize, tickSize, quoteToEur);

        var marketOpen = sym.MarketHours is not null && sym.MarketHours.IsOpened();
        var canCrossClose = !marketOpen || (sym.MarketHours is not null && sym.MarketHours.TimeTillClose() <= CloseProximityThreshold);

        var tiers = new List<DynamicLeverageTierSpec>();
        if (sym.DynamicLeverage is not null && sym.DynamicLeverage.Count > 0)
        {
            // R1-M4: cTrader DynamicLeverageTier.Volume is denominated in USD; convert to account currency (EUR) fail-closed.
            decimal usdToAccountRate;
            if (string.Equals(account.Asset.Name, "USD", StringComparison.OrdinalIgnoreCase))
            {
                usdToAccountRate = 1m;
            }
            else
            {
                var rawUsdToAcct = assetConverter.Convert(1d, "USD", account.Asset);
                if (!TryFinitePositiveDecimal(rawUsdToAcct, out usdToAccountRate))
                {
                    failureReason = $"CONTRACT_TERMS_DYNAMIC_LEVERAGE_USD_TO_EUR_UNAVAILABLE:{sym.Name}";
                    return false;
                }
            }

            for (var i = 0; i < sym.DynamicLeverage.Count; i++)
            {
                var t = sym.DynamicLeverage[i];
                if (!TryFinitePositiveDecimal(t.Volume, out var volThresholdUsd) ||
                    !TryFinitePositiveDecimal(t.Leverage, out var tierLev))
                {
                    failureReason = $"CONTRACT_TERMS_INVALID_LEVERAGE_TIER:{sym.Name}";
                    return false;
                }
                decimal volThresholdEur;
                try
                {
                    volThresholdEur = checked(volThresholdUsd * usdToAccountRate);
                }
                catch (OverflowException)
                {
                    failureReason = $"CONTRACT_TERMS_LEVERAGE_TIER_OVERFLOW:{sym.Name}";
                    return false;
                }
                if (volThresholdEur <= 0m)
                {
                    failureReason = $"CONTRACT_TERMS_INVALID_LEVERAGE_TIER:{sym.Name}";
                    return false;
                }
                tiers.Add(new DynamicLeverageTierSpec(volThresholdEur, tierLev));
            }
        }

        var raw = new CloudContractTermsRawInput(
            Symbol: sym.Name,
            QuoteAsset: sym.QuoteAsset.Name,
            AccountCurrency: account.Asset.Name,
            Bid: bid,
            Ask: ask,
            AssetConverterQuoteToEur: quoteToEur,
            TickSize: tickSize,
            TickValueEur: tickValueEur,
            PipSize: pipSize,
            Digits: sym.Digits,
            MinVolumeUnits: minVol,
            VolumeStepUnits: stepVol,
            MaxVolumeUnits: maxVol,
            EstimatedBuyMarginForMinVolEur: buyMarginEur,
            EstimatedSellMarginForMinVolEur: sellMarginEur,
            CommissionPerSidePerUnitEur: commPerUnitEur,
            MinimumCommissionEur: minCommEur,
            PnlConversionFeeRate: pnlConvFeeRate,
            SwapLongPerDayPerUnitEur: swapLongPerUnitEur,
            SwapShortPerDayPerUnitEur: swapShortPerUnitEur,
            SwapCalculationTypeCode: swapTypeCode,
            Swap3DaysRollover: sym.Swap3DaysRollover,
            MarketIsOpened: marketOpen,
            CanCrossClose: canCrossClose,
            GapFractionQ99: gapFractionQ99,
            AccountPreciseLeverage: preciseLev,
            DynamicLeverageTiers: tiers);

        return CloudContractTermsValidator.TryValidateAndBuild(raw, out resolved, out failureReason);
    }

    /// <summary>
    /// P0.3: Queries authentic cTrader Symbol.GetEstimatedMargin(side, finalVolume) for post-sizing
    /// DynamicLeverage verification. Returns null fail-closed if symbol or estimate is invalid.
    /// </summary>
    public static decimal? TryEstimateMarginEur(Symbol? sym, int direction, decimal finalVolumeUnits)
    {
        if (sym is null || (direction != 1 && direction != -1) || finalVolumeUnits <= 0m)
            return null;
        var tradeType = direction > 0 ? TradeType.Buy : TradeType.Sell;
        var est = sym.GetEstimatedMargin(tradeType, (double)finalVolumeUnits);
        return TryFinitePositiveDecimal(est, out var marginEur) ? marginEur : null;
    }

    private static bool TryComputeCommissionPerUnitEur(
        Symbol sym,
        IAccount account,
        IAssetConverter assetConverter,
        decimal midPrice,
        decimal quoteToEur,
        out decimal commPerUnitEur,
        out string? error)
    {
        commPerUnitEur = 0m;
        error = null;
        if (!double.IsFinite(sym.Commission) || sym.Commission < 0d)
        {
            error = $"CONTRACT_TERMS_INVALID_COMMISSION:{sym.Name}";
            return false;
        }
        if (sym.Commission == 0d)
            return true;

        var rate = (decimal)sym.Commission;
        try
        {
            switch (sym.CommissionType)
            {
                case SymbolCommissionType.UsdPerMillionUsdVolume:
                {
                    var usdToEurRaw = string.Equals(account.Asset.Name, "USD", StringComparison.OrdinalIgnoreCase)
                        ? 1d
                        : assetConverter.Convert(1d, "USD", account.Asset);
                    if (!TryFinitePositiveDecimal(usdToEurRaw, out var usdToEur))
                    {
                        error = $"CONTRACT_TERMS_USD_TO_EUR_UNAVAILABLE:{sym.Name}";
                        return false;
                    }
                    // rate USD per 1,000,000 USD notional -> rate / 1,000,000 of notional in EUR.
                    var notionalEurPerUnit = checked(midPrice * quoteToEur);
                    var rateFraction = rate / 1_000_000m;
                    commPerUnitEur = checked(notionalEurPerUnit * rateFraction * (usdToEur > 0m ? 1m : 1m));
                    return true;
                }
                case SymbolCommissionType.UsdPerOneLot:
                {
                    if (!TryFinitePositiveDecimal(sym.LotSize, out var lotSize))
                    {
                        error = $"CONTRACT_TERMS_INVALID_LOT_SIZE:{sym.Name}";
                        return false;
                    }
                    var usdToEurRaw = string.Equals(account.Asset.Name, "USD", StringComparison.OrdinalIgnoreCase)
                        ? 1d
                        : assetConverter.Convert(1d, "USD", account.Asset);
                    if (!TryFinitePositiveDecimal(usdToEurRaw, out var usdToEur))
                    {
                        error = $"CONTRACT_TERMS_USD_TO_EUR_UNAVAILABLE:{sym.Name}";
                        return false;
                    }
                    commPerUnitEur = checked((rate * usdToEur) / lotSize);
                    return true;
                }
                case SymbolCommissionType.PercentageOfTradingVolume:
                {
                    var notionalEurPerUnit = checked(midPrice * quoteToEur);
                    commPerUnitEur = checked(notionalEurPerUnit * (rate / 100m));
                    return true;
                }
                case SymbolCommissionType.QuoteCurrencyPerOneLot:
                {
                    if (!TryFinitePositiveDecimal(sym.LotSize, out var lotSize))
                    {
                        error = $"CONTRACT_TERMS_INVALID_LOT_SIZE:{sym.Name}";
                        return false;
                    }
                    commPerUnitEur = checked((rate * quoteToEur) / lotSize);
                    return true;
                }
                default:
                    error = $"CONTRACT_TERMS_UNSUPPORTED_COMMISSION_TYPE:{sym.Name}:{sym.CommissionType}";
                    return false;
            }
        }
        catch (OverflowException)
        {
            error = $"CONTRACT_TERMS_COMMISSION_OVERFLOW:{sym.Name}";
            return false;
        }
    }

    private static bool TryComputeMinCommissionEur(
        Symbol sym,
        IAccount account,
        IAssetConverter assetConverter,
        out decimal minCommEur,
        out string? error)
    {
        minCommEur = 0m;
        error = null;
        if (!double.IsFinite(sym.MinCommission) || sym.MinCommission < 0d)
        {
            error = $"CONTRACT_TERMS_INVALID_MIN_COMMISSION:{sym.Name}";
            return false;
        }
        if (sym.MinCommission == 0d)
            return true;

        var minRate = (decimal)sym.MinCommission;
        Asset? minAsset = sym.MinCommissionType == SymbolMinCommissionType.QuoteAsset
            ? sym.QuoteAsset
            : sym.MinCommissionAsset;
        if (minAsset is null)
        {
            error = $"CONTRACT_TERMS_MIN_COMMISSION_ASSET_NULL:{sym.Name}";
            return false;
        }
        if (string.Equals(minAsset.Name, account.Asset.Name, StringComparison.OrdinalIgnoreCase))
        {
            minCommEur = minRate;
            return true;
        }
        var conv = assetConverter.Convert((double)minRate, minAsset, account.Asset);
        if (!TryFinitePositiveDecimal(conv, out minCommEur))
        {
            error = $"CONTRACT_TERMS_MIN_COMMISSION_CONVERSION_FAILED:{sym.Name}";
            return false;
        }
        return true;
    }

    private static decimal ComputeSwapPerDayPerUnitEur(
        int swapTypeCode,
        decimal swapValue,
        decimal bid,
        decimal pipSize,
        decimal tickSize,
        decimal quoteToEur)
    {
        if (swapValue == 0m)
            return 0m;
        // Track A PR-A1 (A3): single swap authority in Mxm.Core (no duplicated formula / day-count here).
        var perUnitQuote = Mxm.Core.NativeBrokerContractCosts.SwapAmountPerUnitQuote(swapTypeCode, swapValue, bid, pipSize, tickSize);
        return perUnitQuote is decimal q ? q * quoteToEur : 0m;
    }

    /// <summary>
    /// Delegates to canonical CloudContractTermsValidator.TryResolveTwoHopUsdRate (single source of truth, R1-m3).
    /// </summary>
    public static bool TryResolveTwoHopUsdRate(
        string? quoteAsset,
        string? accountCurrency,
        Func<string, decimal?> midPriceResolver,
        out decimal rate) =>
        CloudContractTermsValidator.TryResolveTwoHopUsdRate(quoteAsset, accountCurrency, midPriceResolver, out rate);

    private static bool TryResolveTwoHopUsdRate(
        string? quoteAsset,
        string? accountCurrency,
        Symbols? symbols,
        out decimal rate)
    {
        rate = 0m;
        if (symbols is null)
            return false;
        return CloudContractTermsValidator.TryResolveTwoHopUsdRate(
            quoteAsset,
            accountCurrency,
            symName =>
            {
                if (!symbols.Exists(symName)) return null;
                var s = symbols.GetSymbol(symName);
                if (s is null || !double.IsFinite(s.Bid) || !double.IsFinite(s.Ask) || s.Bid <= 0d || s.Ask < s.Bid)
                    return null;
                return ((decimal)s.Bid + (decimal)s.Ask) / 2m;
            },
            out rate);
    }

    private static bool TryFinitePositiveDecimal(double value, out decimal result)
    {
        result = 0m;
        if (!double.IsFinite(value) || value <= 0d)
            return false;
        try
        {
            result = (decimal)value;
            return result > 0m;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
