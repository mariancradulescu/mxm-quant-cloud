namespace Mxm.Core;

// Constant current quote spread, FX and side-specific commission schedule.
// This is a conditional projection, NOT a future broker quote or settlement.
// Price friction is expressed in total quote currency before signed conversion.
// No funding or risk reserve is treated as a realized cash debit.
public sealed record NativeExecutableFxProjection(decimal Credit,decimal Debit,
    decimal PriceDragQuote,decimal SeparateFeesEur)
{
    public static NativeExecutableFxProjection FromQuote(LedgerQuote q,int side,decimal units,
        decimal entrySlip,decimal exitSlip)
    {
        if(side is not (1 or -1)||units<=0m||q.Bid<=0m||q.Ask<q.Bid||
            q.EurCredit<=0m||q.EurDebit<q.EurCredit||entrySlip<0m||exitSlip<0m||
            q.ExitFeePerUnit<0m||q.SellFeePerUnit is <0m||q.ExitFeeFloor<0m)
            throw new ArgumentException("EXECUTABLE_FX_PROJECTION_INPUT");
        return new(q.EurCredit,q.EurDebit,units*((q.Ask-q.Bid)+entrySlip+exitSlip),
            NativeFundedLedger.Fee(q,units,side)+NativeFundedLedger.Fee(q,units,-side));
    }
    public decimal StationaryDebitEur=>PriceDragQuote*Debit+SeparateFeesEur;
    public decimal Convert(decimal movementQuote)=>movementQuote*(movementQuote>=0m?Credit:Debit);
    public decimal LegacyNet(decimal movementQuote,decimal fundingCeiling)
        =>Convert(movementQuote)-StationaryDebitEur-fundingCeiling;
    public decimal ExecutableNet(decimal movementQuote,decimal fundingCeiling)
        =>Convert(movementQuote-PriceDragQuote)-SeparateFeesEur-fundingCeiling;
    // Signed-FX split bias is independent of separately booked fees and carry.
    public decimal AnalyticDifference(decimal movementQuote)
        =>(Debit-Credit)*Math.Min(Math.Max(movementQuote,0m),PriceDragQuote);
}

public sealed record NativeFxProjectionComparison(decimal LegacyNetMeanEur,decimal LegacyNetLowerEur,
    decimal ExecutableNetMeanEur,decimal ExecutableNetLowerEur,decimal WeightedChangedFraction,
    decimal WeightedNetPositiveFlipFraction,decimal WeightedMeanDifferenceEur,decimal MinimumDifferenceEur,
    decimal MaximumDifferenceEur,int PathRows,decimal PriceDragQuote,decimal SeparateFeesEur,
    decimal FundingDebitCeilingEur)
{
    public string? LegacySelectedResolution {get;init;}
    public decimal? LegacySelectedNetLowerEur {get;init;}
    public decimal? LegacySelectedGrossLowerEur {get;init;}
    public bool? NearFundingKnown {get;init;}
    public bool? FarFundingKnown {get;init;}
    public bool? NearSupported {get;init;}
    public bool? FarSupported {get;init;}
    public bool? FarOnlyPositive {get;init;}
}

// Exact economic offer identity, scoped to one observation and one policy/cost
// scenario. It intentionally excludes predictor/family identity. Distinct
// terms, geometry or direction never collapse; no claim of independent alpha.
public sealed record NativeEconomicOfferIdentity(long At,string Symbol,int Side,decimal Units,
    decimal Stop,decimal Target,string Resolution,decimal Bid,decimal Ask,
    decimal Credit,decimal Debit,decimal PriceDragQuote,decimal FeesEur,decimal FundingCeiling);
