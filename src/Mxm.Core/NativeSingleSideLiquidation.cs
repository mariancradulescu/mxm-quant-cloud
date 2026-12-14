namespace Mxm.Core;

// A one-sided liquidation mark is a monetary operand, not a quote or fill.
// No opposite price, executable spread, margin, or historical tariff is inferred.
public sealed record NativeSingleSideLiquidation(decimal ConvertedPriceMovementEur,decimal ExitFeeEur,
    decimal FloatingAfterExitCostsEur,bool HistoricalExecutionCertified=false);

public static partial class NativeBrokerContractCosts
{
    public static NativeSingleSideLiquidation DeclaredResearchSingleSideLiquidation(
        NativeResearchMonetaryScenario scenario,long at,long observedAt,int heldSide,decimal units,
        decimal entry,decimal exitSide,decimal slippage,NativeOriginalFxRate fx,
        decimal usdToEur,decimal? minimumFeeAssetToEur)
    {
        scenario.Validate(at,units);
        var c=scenario.CapturedContract;
        if(heldSide is not (1 or -1)||entry<=0m||exitSide<=0m||slippage<0m||
            observedAt<=0||observedAt>at||at-observedAt>30000L||
            fx.CreditToEur<=0m||fx.DebitToEur<fx.CreditToEur||usdToEur<0m||
            minimumFeeAssetToEur is <=0m||
            (RequiresUsdCommissionRate(c)&&usdToEur==0m))
            throw new ArgumentException("SINGLE_SIDE_LIQUIDATION_OPERAND_INVALID");
        decimal pnl=c.QuoteAsset=="EUR"?0m:c.PnlConversionFeeBps/10000m;
        decimal credit=fx.CreditToEur*(1-pnl),debit=fx.DebitToEur*(1+pnl);
        decimal floorRate=c.PreciseMinimumWire==0?0m:
            c.MinimumCommissionType==2?fx.DebitToEur:
            c.MinimumCommissionAsset==c.QuoteAsset?fx.DebitToEur:
            c.MinimumCommissionAsset=="USD"?usdToEur:
            minimumFeeAssetToEur??throw new ArgumentException("SINGLE_SIDE_MINIMUM_FX_UNKNOWN");
        decimal floor=c.PreciseMinimumWire/Wire*floorRate;
        // Commission is evaluated on the observed executable side, not on
        // a midpoint or the slippage-adjusted price, as in the original model.
        decimal fee=Math.Max(CommissionPerUnit(c,exitSide,fx.DebitToEur,usdToEur)*units,floor);
        decimal exit=NativeExecutableEconomics.ExitPrice(exitSide,heldSide,slippage);
        if(exit<=0m)throw new ArgumentException("SINGLE_SIDE_LIQUIDATION_EXECUTABLE_PRICE");
        decimal movement=heldSide*units*(exit-entry);
        decimal converted=movement*(movement>=0m?credit:debit);
        return new(converted,fee,converted-fee);
    }
}
