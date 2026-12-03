namespace Mxm.Core;

// Position and executable mark actually witnessed BEFORE the management action.
// Entry costs and funding already consumed are conserved, but are not future
// rewards. LedgerFactsCount identifies the decision's financial-event prefix.
public sealed record NativeOriginalManagementBasis(LedgerPosition Position,LedgerQuote Quote,int LedgerFactsCount,
    decimal RequestedCloseUnits,bool AccruedFundingKnown,bool PriorPathComplete);
public sealed record NativeOriginalManagementLabel(long DecisionSequence,string ReceiptHash,string BookDomain,
    string EpisodeId,long At,long ClosedAt,long AvailableAt,string Status,string Target,decimal Units,
    decimal RemainingRiskEur,decimal? LiquidateNowCashEur,decimal? FuturePriceCashEur,decimal? FutureExitFeesEur,
    decimal? FutureSignedFundingEur,decimal? RemainingNetVsLiquidateEur,int FutureExitFills,
    decimal? RequestedMarginReleaseEur,bool PredictionTargetMatched,decimal? PredictionErrorEur,
    decimal? CapitalOpportunityCostEur=null,bool FullVolumeHoldCounterfactualCertified=false);

// This labels the REALISED subsequent management policy, not an unexecuted
// full-volume HOLD to an arbitrary horizon. It never submits orders or changes
// management. A price-path or fixed-horizon prediction needs its own matched
// target and feasibility evidence before its error can be scored.
public static class NativeOriginalManagementLearning
{
    public const string Target="REALIZED_POLICY_CONTINUATION_VS_LIQUIDATE_NOW";
    public static NativeOriginalManagementLabel Reconcile(NativeOriginalDecisionReceipt receipt,string book,
        long closedAt,long availableAt,bool futureCashAndFundingComplete,LedgerEvent[] facts)
        =>ReconcileIndexed(receipt,book,closedAt,availableAt,futureCashAndFundingComplete,facts.Length,
            facts.Select((fact,index)=>(index,fact)));
    internal static NativeOriginalManagementLabel ReconcileIndexed(NativeOriginalDecisionReceipt receipt,string book,
        long closedAt,long availableAt,bool futureCashAndFundingComplete,int factCount,
        IEnumerable<(int Index,LedgerEvent Fact)> indexed)
    {
        var d=NativeOriginalDecisionMemory.Read(receipt);var b=d.ManagementBasis;
        if(d.BookDomain!=book||d.Stage!="MANAGEMENT"||d.EpisodeId is null||b is null||
            b.Position.Id!=d.EpisodeId||b.Position.Symbol!=d.Symbol||b.Position.Side!=d.Side||
            b.Position.Units!=d.Units||b.Position.EntryAt>d.At||b.LedgerFactsCount<0||b.LedgerFactsCount>factCount||
            closedAt<d.At||availableAt<closedAt||b.RequestedCloseUnits<0m||b.RequestedCloseUnits>d.Units)
            throw new ArgumentException("ORIGINAL_MANAGEMENT_LABEL_BINDING");
        NativeOriginalManagementLabel Unresolved(string status)=>new(receipt.Sequence,receipt.Hash,book,d.EpisodeId,
            d.At,closedAt,availableAt,status,Target,d.Units,d.RiskEur,null,null,null,null,null,0,null,false,null);
        var p=b.Position;var q=b.Quote;
        if(p.MonetaryDomain!="MODEL_REPLAY")return Unresolved("BROKER_EXIT_COST_AND_CONVERSION_NOT_SUPPLIED");
        if(!b.AccruedFundingKnown)return Unresolved("DECISION_ACCRUED_FUNDING_NOT_RECONCILED");
        if(!b.PriorPathComplete||!futureCashAndFundingComplete)return Unresolved("INCOMPLETE_FINANCED_PATH_OR_FUTURE_FUNDING");
        if(q.Symbol!=d.Symbol||q.At!=d.At||p.EntryPrice is null||q.Bid<=0m||q.Ask<q.Bid||
            q.EurCredit<=0m||q.EurDebit<q.EurCredit||q.ExitFeePerUnit<0m||q.SellFeePerUnit is <0m||
            q.ExitFeeFloor<0m||q.LiquidationSlippagePerSide is <0m)
            return Unresolved("EXECUTABLE_DECISION_MARK_NOT_WITNESSED");
        // AvailableAt, identity and the exact native event prefix are retained.
        var future=indexed.Where(x=>x.Index>=b.LedgerFactsCount).Select(x=>x.Fact).Where(f=>f.PositionId==d.EpisodeId&&
            f.Kind is "CLOSE_FILL" or "FINANCING" or "CLOSED_FUNDING_SETTLEMENT").ToArray();
        if(future.Any(f=>f.Symbol!=d.Symbol||f.At<d.At||f.At>availableAt||f.AvailableAt>availableAt)||
            future.Select(f=>f.EventId).Distinct(StringComparer.Ordinal).Count()!=future.Length)
            throw new ArgumentException("ORIGINAL_MANAGEMENT_FUTURE_FACT_SCOPE");
        var exits=future.Where(f=>f.Kind=="CLOSE_FILL").ToArray();
        if(exits.Length==0||exits.Sum(f=>f.Units)!=d.Units||exits.Max(f=>f.At)!=closedAt||
            exits.Any(f=>f.At<=d.At||f.At>closedAt||f.Units<=0m||f.ExecutionPrice<=0m||f.FeeEur<0m))
            return Unresolved("REMAINING_VOLUME_OR_CLOSE_PATH_NOT_RECONCILED");
        decimal price=0m,exitFees=0m;
        foreach(var f in exits)
        {
            var quotes=f.Quotes.Where(v=>v.Symbol==d.Symbol&&v.At==f.At).ToArray();
            if(quotes.Length!=1||quotes[0].EurCredit<=0m||quotes[0].EurDebit<quotes[0].EurCredit)
                return Unresolved("FUTURE_EXIT_CONVERSION_NOT_WITNESSED");
            price+=NativeFundedLedger.ConvertQuote(quotes[0],d.Side*f.Units*(f.ExecutionPrice-p.EntryPrice.Value));
            exitFees+=f.FeeEur;
        }
        decimal liquidate=NativeExecutableEconomics.ExitPrice(d.Side>0?q.Bid:q.Ask,d.Side,
            q.LiquidationSlippagePerSide??p.SlippagePerSide);
        decimal now=NativeFundedLedger.ConvertQuote(q,d.Side*d.Units*(liquidate-p.EntryPrice.Value))-
            NativeFundedLedger.Fee(q,d.Units,-d.Side);
        decimal funding=future.Where(f=>f.Kind is "FINANCING" or "CLOSED_FUNDING_SETTLEMENT").Sum(f=>f.SignedFinancingEur);
        decimal reward=price-exitFees+funding-now;
        bool matched=d.Prediction?.Target==Target&&d.Prediction.HorizonMs is null;
        // Paid entry commission/conversion and pre-decision funding deliberately
        // do not enter either prospective cash alternative.
        return new(receipt.Sequence,receipt.Hash,book,d.EpisodeId,d.At,closedAt,availableAt,"RECONCILED_POLICY_REMAINING_CASH",
            Target,d.Units,d.RiskEur,now,price,exitFees,funding,reward,exits.Length,
            b.RequestedCloseUnits*q.MarginPerUnit,matched,matched?reward-d.Prediction!.NetEur:null);
    }
}
