namespace Mxm.Core;

// Price-free monetary operands for conditional remaining-action distributions.
// This is an audit view of a supplied causal path model, never a quote generator,
// a fill certificate, or permission to release capital before confirmation.
public sealed record NativeRemainingAuditPath(string PathHash,long SourceOrigin,long AvailableAt,decimal Weight,
    decimal ClosedUnits,decimal ResidualUnits,long? CloseAt,long? ResidualExitAt,
    decimal CloseConvertedMovementEur,decimal CloseExitFeeEur,
    decimal ResidualConvertedMovementEur,decimal ResidualExitFeeEur,
    decimal FutureSignedFundingEur,decimal AdditionalDebitEur,decimal CompetingCapitalValueEur,
    decimal IncrementalNetEur,decimal UtilityEur);
public sealed record NativeRemainingAuditTotals(int Paths,int DistinctOrigins,int MaturityDays,long LatestAvailableAt,
    decimal ExpectedIncrementalNetEur,decimal ExpectedCompetingCapitalValueEur,decimal ExpectedUtilityEur,
    decimal ExpectedExitCommissionsEur,decimal ExpectedFutureSignedFundingEur,decimal ExpectedAdditionalDebitEur,
    decimal PositiveProbability,decimal NegativeProbability,decimal ZeroProbability,
    decimal Q10,decimal Q50,decimal Q90,decimal WorstProjectedIncrementalLossEur);
public sealed record NativeRemainingMonetaryAuditReceipt(string Version,string PositionHash,string ComparisonHash,
    long DecisionAt,string Action,decimal OriginalUnits,decimal MinimumUnits,decimal UnitStep,
    decimal CurrentConvertedMovementEur,decimal CurrentExitFeeEur,decimal CurrentLiquidationIncrementEur,
    decimal AlreadyBookedEntryFeeEur,decimal AlreadyBookedEntryConversionEur,
    decimal AlreadyBookedFundingEur,decimal AlreadyBookedLateFundingAllocatedToHeldEur,
    decimal CurrentHeldMarginEur,decimal RequestedMarginReleaseEur,decimal ActualMarginReleasedOnRequestEur,
    NativeRemainingAuditPath[] Paths,NativeRemainingAuditTotals Totals)
{
    public bool RawPricesIncluded=>false;
    public bool BrokerIdentifiersIncluded=>false;
    public bool HistoricalBrokerMonetaryAuthorityCertified=>false;
    public bool CompleteCommonPortfolioReconciled=>false;
    public bool IndependentConfirmation=>false;
    public bool OrdersEnabled=>false;
}
public static class NativeRemainingMonetaryAudit
{
    public const string Version="MXM_REMAINING_MONETARY_OPERANDS_V1";
    public static NativeRemainingMonetaryAuditReceipt? Project(NativeRemainingMoneyState state,
        IEnumerable<NativeRemainingActionPath> paths)
    {
        var source=paths.ToArray();
        var value=NativeRemainingActionEconomics.Evaluate(state,source);
        if(value is null)return null;
        return ProjectValidated(state,source,value);
    }
    internal static NativeRemainingMonetaryAuditReceipt ProjectValidated(NativeRemainingMoneyState state,
        NativeRemainingActionPath[] source,NativeRemainingValueDistribution value)
    {
        var held=state.Position;
        decimal Fee(LedgerQuote? q,decimal units)=>units==0m?0m:NativeFundedLedger.Fee(q!,units,-held.Side);
        decimal Liquidation(LedgerQuote? q,decimal units)=>units==0m?0m:
            NativeExecutableEconomics.LiquidationIncremental(q!,held.Side,units,held.EntryPrice!.Value);
        var by=value.Distribution.ToDictionary(x=>x.PathIdentity,StringComparer.Ordinal);
        var operands=source.OrderBy(x=>x.PathIdentity,StringComparer.Ordinal).Select(x=>{
            var money=by[x.PathIdentity];
            return new NativeRemainingAuditPath(NativeActionTargets.Hash(x.PathIdentity),x.SourceOrigin,x.AvailableAt,x.Weight,
                x.ClosedUnits,x.ResidualUnits,x.CloseProjection?.At,x.ResidualExitProjection?.At,
                Liquidation(x.CloseProjection,x.ClosedUnits)+Fee(x.CloseProjection,x.ClosedUnits),Fee(x.CloseProjection,x.ClosedUnits),
                Liquidation(x.ResidualExitProjection,x.ResidualUnits)+Fee(x.ResidualExitProjection,x.ResidualUnits),Fee(x.ResidualExitProjection,x.ResidualUnits),
                x.FutureSignedFunding!.Value,x.AdditionalUnembeddedDebit!.Value,x.CompetingCapitalValue!.Value,
                money.IncrementalNet,money.IncrementalNet-money.CompetingCapitalValue);
        }).ToArray();
        decimal currentFee=Fee(state.CurrentMark,held.Units);
        var totals=new NativeRemainingAuditTotals(value.Paths,value.DistinctOrigins,value.MaturityDays,value.LatestAvailableAt,
            value.ExpectedIncrementalNet,value.ExpectedCompetingCapitalValue,value.ExpectedUtility,
            value.ExpectedExitCommissions,value.ExpectedFutureSignedFunding,value.ExpectedAdditionalDebit,
            value.PositiveProbability,value.NegativeProbability,value.ZeroProbability,value.Q10,value.Q50,value.Q90,
            value.WorstProjectedIncrementalLoss);
        return new(Version,NativeActionTargets.Hash(held.Id),NativeActionTargets.Hash(value.ComparisonKey),
            state.DecisionAt,value.Action,held.Units,state.MinimumUnits,state.UnitStep,
            value.CurrentLiquidationIncrement+currentFee,currentFee,value.CurrentLiquidationIncrement,
            held.EntryFeeRemaining,held.EntryConversionRemaining,held.FinancingRemaining,
            state.BookedLateFundingAllocatedToHeld,
            state.CurrentMark.MarginPerUnit*held.Units,state.CurrentMark.MarginPerUnit*value.ClosedUnits,0m,operands,totals);
    }
}
