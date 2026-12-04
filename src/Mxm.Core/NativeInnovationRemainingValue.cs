namespace Mxm.Core;

public sealed record NativeInnovationRemainingEstimate(decimal GrossIncrementEur,decimal FundingDebitCeilingEur,
    decimal NetAfterDebitCeilingEur,decimal ResidualDispersionEur,string Status);
public static class NativeInnovationRemainingValue
{
    // Conditional continuation versus immediate liquidation. Paid entry costs are sunk.
    // Constant spread, exit fee, execution debit and FX routes cancel only under this
    // stated research model; their future change and bracket paths remain unproven.
    // A funding ceiling is a conservative planning debit, never a ledger posting.
    public static NativeInnovationRemainingEstimate? Estimate(NativeInnovationForecast forecast,long at,
        decimal currentBid,int side,decimal units,decimal eurCredit,decimal eurDebit,decimal? fundingDebitCeiling)
    {
        if(!NativeReconstructibleInnovation.IsFresh(forecast,at)||side is not (-1 or 1)||units<=0m||
            currentBid<=0m||eurCredit<=0m||eurDebit<=0m||fundingDebitCeiling is not >=0m)return null;
        decimal change=side*units*(forecast.AnchorPrice+forecast.MeanPriceChange-currentBid);
        decimal gross=change*(change>=0m?eurCredit:eurDebit);
        return new(gross,fundingDebitCeiling.Value,gross-fundingDebitCeiling.Value,
            units*forecast.ResidualStandardDeviation*eurDebit,
            "CONDITIONAL_MARK_TO_FORECAST_NET_AFTER_FUNDING_CEILING_CONSTANT_EXIT_TERMS_NOT_VALIDATED_PATH_VALUE");
    }
}
