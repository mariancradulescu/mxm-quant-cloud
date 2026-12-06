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
    decimal? CapitalOpportunityCostEur=null,bool FullVolumeHoldCounterfactualCertified=false)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? FundingScope {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? PriorWindowFundingCancelledEur {get;init;}
}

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
            facts.Select((fact,index)=>(index,fact)),ExactExitQuotePrefix(facts));
    // The historical cash label remains available unchanged. The incremental
    // target is qualified separately; never relabel old predictions.
    public static NativeOriginalManagementLabel ReconcileIncremental(NativeOriginalDecisionReceipt receipt,string book,
        long closedAt,long availableAt,bool futureCashAndFundingComplete,LedgerEvent[] facts)
        =>ReconcileIndexed(receipt,book,closedAt,availableAt,futureCashAndFundingComplete,facts.Length,
            facts.Select((fact,index)=>(index,fact)),ExactExitQuotePrefix(facts),true);

    // The funded ledger admits quotes from earlier facts in the same event
    // prefix, not only quotes attached to CLOSE_FILL. Recover exact-clock
    // witnesses once, with no later event, stale quote, or FX substitution.
    internal static Dictionary<string,LedgerQuote> ExactExitQuotePrefix(IEnumerable<LedgerEvent> facts)
    {
        var current=new Dictionary<string,(LedgerQuote Quote,bool Ambiguous,bool Available)>(StringComparer.Ordinal);
        var exits=new Dictionary<string,LedgerQuote>(StringComparer.Ordinal);
        long previous=-1;
        foreach(var f in facts)
        {
            if(f.At<previous)throw new ArgumentException("ORIGINAL_MANAGEMENT_PREFIX_ORDER");
            previous=f.At;
            foreach(var q in f.Quotes)
            {
                if(q.At>f.At||q.EurCredit<=0m||q.EurDebit<q.EurCredit||q.Bid<=0m||q.Ask<q.Bid)continue;
                if(current.TryGetValue(q.Symbol,out var old))
                {
                    if(q.At<old.Quote.At)continue;
                    if(q.At==old.Quote.At)
                    {
                        current[q.Symbol]=(old.Quote,old.Ambiguous||old.Quote!=q,old.Available||f.AvailableAt<=f.At);
                        continue;
                    }
                }
                current[q.Symbol]=(q,false,f.AvailableAt<=f.At);
            }
            if(f.Kind=="CLOSE_FILL"&&current.TryGetValue(f.Symbol,out var witness)&&
                !witness.Ambiguous&&witness.Available&&witness.Quote.At==f.At)
            {
                if(!exits.TryAdd(f.EventId,witness.Quote))throw new ArgumentException("ORIGINAL_MANAGEMENT_DUPLICATE_EXIT");
            }
        }
        return exits;
    }
    internal static NativeOriginalManagementLabel ReconcileIndexed(NativeOriginalDecisionReceipt receipt,string book,
        long closedAt,long availableAt,bool futureCashAndFundingComplete,int factCount,
        IEnumerable<(int Index,LedgerEvent Fact)> indexed,IReadOnlyDictionary<string,LedgerQuote>? exactExitQuotes=null,bool incrementalFundingScope=false)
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
        var positionFacts=indexed.Where(x=>x.Fact.PositionId==d.EpisodeId).ToArray();
        var future=positionFacts.Where(x=>x.Index>=b.LedgerFactsCount).Select(x=>x.Fact).Where(f=>f.PositionId==d.EpisodeId&&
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
            // If the original complete prefix is supplied it is authoritative:
            // a conflicting or absent exact-clock mark cannot be rescued by
            // independently inspecting one event after the fact.
            LedgerQuote? exit=null;
            if(exactExitQuotes is not null)exactExitQuotes.TryGetValue(f.EventId,out exit);
            else
            {
                var attached=f.Quotes.Where(v=>v.Symbol==d.Symbol&&v.At==f.At).ToArray();
                if(attached.Length==1)exit=attached[0];
            }
            if(exit is null||exit.Symbol!=d.Symbol||exit.At!=f.At||exit.EurCredit<=0m||exit.EurDebit<exit.EurCredit)
                return Unresolved("FUTURE_EXIT_CONVERSION_NOT_WITNESSED");
            decimal exitSlip=f.ObservedExitSlippagePerSide??p.SlippagePerSide;
            if(exitSlip<0m||NativeExecutableEconomics.ExitPrice(d.Side>0?exit.Bid:exit.Ask,d.Side,exitSlip)!=f.ExecutionPrice||
                NativeFundedLedger.Fee(exit,f.Units,-d.Side)!=f.FeeEur)
                return Unresolved("FUTURE_EXIT_EXECUTION_BASIS_NOT_EXACT");
            price+=NativeFundedLedger.ConvertQuote(exit,d.Side*f.Units*(f.ExecutionPrice-p.EntryPrice.Value));
            exitFees+=f.FeeEur;
        }
        decimal liquidate=NativeExecutableEconomics.ExitPrice(d.Side>0?q.Bid:q.Ask,d.Side,
            q.LiquidationSlippagePerSide??p.SlippagePerSide);
        decimal now=NativeFundedLedger.ConvertQuote(q,d.Side*d.Units*(liquidate-p.EntryPrice.Value))-
            NativeFundedLedger.Fee(q,d.Units,-d.Side);
        decimal funding=future.Where(f=>f.Kind is "FINANCING" or "CLOSED_FUNDING_SETTLEMENT").Sum(f=>f.SignedFinancingEur);
        decimal cancelled=0m;
        if(incrementalFundingScope)
        {
            // FINANCING is a cumulative-window delta, booked at its proof
            // clock. CLOSED_FUNDING_SETTLEMENT carries an explicit ended
            // exposure. A prior ended window is common to both alternatives.
            // A nonzero correction spanning the decision is admissible only
            // when the original exact accrued basis and canonical exposure
            // identify the same remaining volume. Otherwise fail closed.
            foreach(var (index,f) in positionFacts.Where(x=>x.Index>=b.LedgerFactsCount&&
                x.Fact.Kind is "FINANCING" or "CLOSED_FUNDING_SETTLEMENT"))
            {
                if(f.SignedFinancingEur==0m)continue;
                if(f.Reason is not ("CONDITIONAL_SCENARIO_FUNDING_MODEL_SETTLEMENT" or "SUPPORTED_ACCRUED_FUNDING_MODEL_SETTLEMENT" or "SUPPORTED_CLOSED_EXPOSURE_FUNDING_SETTLEMENT"))
                    return Unresolved("FUNDING_INCREMENTAL_PROOF_KIND_UNKNOWN");
                long through=f.CalibratedThrough;
                if(f.Side!=p.Side||f.Units<=0m||through<=p.EntryAt||through>f.At||
                    f.AvailableAt<through||f.AvailableAt>f.At)
                    return Unresolved("FUNDING_INCREMENTAL_CLOCK_OR_VOLUME_UNKNOWN");
                long from=p.EntryAt;
                if(f.Kind=="CLOSED_FUNDING_SETTLEMENT")
                {
                    if(f.FundingFromExclusive is not long start||start>=through)
                        return Unresolved("FUNDING_INCREMENTAL_WINDOW_UNKNOWN");
                    from=positionFacts.Where(x=>x.Fact.Kind=="CLOSE_FILL"&&x.Fact.At<through)
                        .Select(x=>x.Fact.At).DefaultIfEmpty(p.EntryAt).Max();
                    if(start!=from||!positionFacts.Any(x=>x.Index<index&&x.Fact.Kind=="CLOSE_FILL"&&x.Fact.At==through))
                        return Unresolved("FUNDING_INCREMENTAL_WINDOW_IDENTITY");
                }
                else
                {
                    if(through!=f.At||f.FundingFromExclusive is not null)
                        return Unresolved("FUNDING_INCREMENTAL_ACTIVE_PROOF_UNKNOWN");
                    from=positionFacts.Where(x=>x.Index<index&&x.Fact.Kind=="CLOSE_FILL")
                        .Select(x=>x.Fact.At).DefaultIfEmpty(p.EntryAt).Max();
                    if(from>=through)return Unresolved("FUNDING_INCREMENTAL_ACTIVE_WINDOW_IDENTITY");
                }
                // Remaining exposure immediately before the ending/active
                // proof. Include closing fills at through for an ended window.
                decimal exposure=positionFacts.Where(x=>x.Fact.Kind=="CLOSE_FILL"&&
                    (f.Kind=="CLOSED_FUNDING_SETTLEMENT"?x.Fact.At>=through:x.Index>index))
                    .Sum(x=>x.Fact.Units);
                if(exposure!=f.Units)
                    return Unresolved("FUNDING_INCREMENTAL_EXPOSURE_MISMATCH");
                if(through<=d.At)
                {
                    // No future economic exposure; late cash is common.
                    // Do not turn a contradiction of the decision's known
                    // accrued basis into a certified incremental label.
                    return Unresolved("FUNDING_PRIOR_WINDOW_LATE_NONZERO_CONTRADICTION");
                }
                if(from<d.At)
                {
                    // The receipt does not preserve the cumulative amount
                    // and proof identity at the decision for this window.
                    // A correction might concern earlier exposure. No split
                    // by time or volume without that witness.
                    return Unresolved("FUNDING_STRADDLES_DECISION_WITHOUT_PREFIX_AMOUNT");
                }
            }
        }
        decimal reward=price-exitFees+funding-now;
        bool matched=d.Prediction?.Target==Target&&d.Prediction.HorizonMs is null;
        // Paid entry commission/conversion and pre-decision funding deliberately
        // do not enter either prospective cash alternative.
        return new(receipt.Sequence,receipt.Hash,book,d.EpisodeId,d.At,closedAt,availableAt,"RECONCILED_POLICY_REMAINING_CASH",
            Target,d.Units,d.RiskEur,now,price,exitFees,funding,reward,exits.Length,
            b.RequestedCloseUnits*q.MarginPerUnit,matched,matched?reward-d.Prediction!.NetEur:null)
            {FundingScope=incrementalFundingScope?"EXACT_POST_DECISION_WINDOW_DELTAS":null,PriorWindowFundingCancelledEur=incrementalFundingScope?cancelled:null};
    }
}
