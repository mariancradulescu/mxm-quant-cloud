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

    // Price forecasts are on the bid series. Under explicitly constant future
    // spread, the short liquidation destination is bid forecast + current spread.
    public static NativeInnovationContinuation? CompareLiquidation(NativeInnovationForecast forecast,long at,
        decimal bid,decimal ask,int side,decimal units,decimal eurCredit,decimal eurDebit,decimal? ceiling,
        NativeInnovationContinuationCosts? costs)
    {
        if(bid<=0m||ask<bid)return null;
        return Compare(side<0?forecast with {AnchorPrice=forecast.AnchorPrice+ask-bid}:forecast,at,
            side<0?ask:bid,side,units,eurCredit,eurDebit,ceiling,costs);
    }

    // Experimental diagnostic, not a trading decision or ledger posting.
    // The optional estimates are incremental versus liquidating now. Negative
    // cost means a credit or a saving. Missing estimates remain unknown.
    // The funding cap is retained independently of the expected funding.
    public static NativeInnovationContinuation? Compare(NativeInnovationForecast forecast,long at,
        decimal currentBid,int side,decimal units,decimal eurCredit,decimal eurDebit,
        decimal? fundingDebitCeiling,NativeInnovationContinuationCosts? costs)
    {
        if(!NativeReconstructibleInnovation.IsFresh(forecast,at)||side is not (-1 or 1)||
            units<=0m||currentBid<=0m||eurCredit<=0m||eurDebit<=0m||
            fundingDebitCeiling is <0m)return null;
        if(costs is not null&&(costs.Symbol!=forecast.Symbol||costs.Side!=side||costs.Units!=units||
            costs.From!=at||costs.Through!=forecast.ValidUntil||costs.AvailableAt<=0||
            costs.AvailableAt>at||costs.SourceSha256 is not {Length:64}||
            !costs.SourceSha256.All(Uri.IsHexDigit)||costs.OpportunityCostEur is <0m||
            (costs.ExpectedFundingDebitEur is decimal expected&&fundingDebitCeiling is decimal ceiling&&expected>ceiling)))
            throw new ArgumentException("CONTINUATION_COST_SCOPE_OR_EVIDENCE");
        decimal change=side*units*(forecast.AnchorPrice+forecast.MeanPriceChange-currentBid);
        decimal gross=change*(change>=0m?eurCredit:eurDebit);
        decimal? central=gross-costs?.ExpectedFundingDebitEur-costs?.ExpectedIncrementalExitDebitEur;
        decimal? incrementalAfterOpportunity=central-costs?.OpportunityCostEur;
        return new(gross, costs?.ExpectedFundingDebitEur, fundingDebitCeiling,
            costs?.ExpectedIncrementalExitDebitEur,costs?.OpportunityCostEur,
            central,incrementalAfterOpportunity,gross-fundingDebitCeiling,
            units*forecast.ResidualStandardDeviation*eurDebit,
            "CONDITIONAL_MARK_TO_FORECAST_NOT_PATH_EXPECTATION_OR_RISK_BOUND");
    }
}

public sealed record NativeInnovationContinuationCosts(string Symbol,int Side,decimal Units,long From,
    long Through,long AvailableAt,string SourceSha256,decimal? ExpectedFundingDebitEur,
    decimal? ExpectedIncrementalExitDebitEur,decimal? OpportunityCostEur);

public sealed record NativeInnovationContinuation(decimal GrossIncrementEur,
    decimal? ExpectedFundingDebitEur,decimal? FundingDebitCeilingEur,
    decimal? ExpectedIncrementalExitDebitEur,decimal? OpportunityCostEur,
    decimal? ConditionalNetIncrementEur,decimal? ConditionalNetAfterOpportunityEur,
    decimal? GrossLessFundingCeilingEur,decimal ResidualDispersionEur,string Status);
