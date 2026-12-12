using System.Text.Json;
using Mxm.Core;
internal static partial class Program
{
    record OriginalCase(string Book,LedgerClosedFragment Closed,LedgerEvent Open,LedgerEvent Request,LedgerEvent Fill,decimal PostedFinancingEur);
    record SnapshotPoint(string Symbol,long BidAt,long? Bid,long AskAt,long? Ask);
    record Snapshot(long At,SnapshotPoint[] Points);
    record OriginalAdmission(string Symbol,int H,long At,decimal Units,decimal NetPerUnit,decimal RiskPerUnit,decimal UnitMargin,string Decision);
    record FrozenBooks(string Book,LedgerSummary Summary,OriginalAdmission[] LateWait,long LastClosedAt);
    static int DiagnoseOriginalAuthority(string work,string output)
    {
        Directory.CreateDirectory(output);
        var original=new EnvironmentData(work,false);var alternate=new EnvironmentData(work,true);
        var snapshots=Read<Snapshot[]>(Path.Combine(work,"snapshots.json")).ToDictionary(x=>x.At);
        var cases=Read<OriginalCase[]>(Path.Combine(work,"cases.json"));
        var result=new List<object>();var target=new List<object>();int matches=0,comparisons=0;
        var unknown=new Dictionary<string,(int Cases,int Recovered)>();
        void Set(EnvironmentData env,long at)
        {
            var row=snapshots[at];Check(row.Points.Select(x=>x.Symbol).OrderBy(x=>x).SequenceEqual(env.M.Symbols.OrderBy(x=>x)),"FORENSIC_SNAPSHOT_ROSTER");
            foreach(var p in row.Points)
            {
                Check(p.BidAt<=at&&p.AskAt<=at,"FORENSIC_FUTURE_POINT_REFUSED");
                env.Points[p.Symbol][0].At=p.BidAt;env.Points[p.Symbol][0].Value=p.Bid is >0?p.Bid/100000m:null;
                env.Points[p.Symbol][1].At=p.AskAt;env.Points[p.Symbol][1].Value=p.Ask is >0?p.Ask/100000m:null;
            }
            env.InvalidateQuoteCaches();
        }
        decimal Converted(LedgerQuote q,decimal amount)=>NativeFundedLedger.ConvertQuote(q,amount);
        decimal Net(OriginalCase c,LedgerQuote q)=>Converted(q,c.Open.Side*c.Closed.Units*((c.Open.Side>0?q.Bid:q.Ask)-c.Open.ExecutionPrice))
            -c.Open.FeeEur-NativeFundedLedger.Fee(q,c.Closed.Units,-c.Open.Side)+c.PostedFinancingEur;
        foreach(var c in cases.OrderBy(x=>x.Request.At).ThenBy(x=>x.Book,StringComparer.Ordinal).ThenBy(x=>x.Closed.PositionId,StringComparer.Ordinal))
        {
            Check(c.Closed.CompletesRoundTrip&&c.Open.Kind=="OPEN_FILL"&&c.Fill.Kind=="CLOSE_FILL"&&c.Request.Kind=="REQUEST_CLOSE"&&
                c.Open.PositionId==c.Closed.PositionId&&c.Request.PositionId==c.Closed.PositionId&&c.Fill.PositionId==c.Closed.PositionId&&
                c.Open.At==c.Closed.OpenedAt&&c.Fill.At==c.Closed.ClosedAt&&c.Open.Units==c.Closed.Units&&c.Fill.Units==c.Closed.Units,
                "FORENSIC_ORIGINAL_CASE_IDENTITY");
            foreach(var e in new[]{c.Open,c.Request,c.Fill})
            {
                Set(original,e.At);
                foreach(var q in e.Quotes)
                {
                    comparisons++;Check(original.Quote(q.Symbol,e.At)==q,"FORENSIC_AUTHENTIC_POINT_QUOTE_PARITY");matches++;
                }
            }
            Set(original,c.Request.At);Set(alternate,c.Request.At);
            var before=original.DiagnoseQuote(c.Closed.Symbol,c.Request.At);var after=alternate.DiagnoseQuote(c.Closed.Symbol,c.Request.At);
            var requested=c.Request.Quotes.SingleOrDefault(x=>x.Symbol==c.Closed.Symbol);
            Check(before.Quote==requested,"FORENSIC_ORIGINAL_REQUEST_AUTHORITY_PARITY");
            if(c.Closed.Reason=="CURRENT_MONETARY_SOURCE_UNKNOWN")
            {
                unknown.TryGetValue(c.Book,out var counts);unknown[c.Book]=(counts.Cases+1,counts.Recovered+(after.Quote is not null?1:0));
                result.Add(new{c.Book,Position=c.Closed.PositionId,c.Closed.Symbol,RequestAt=c.Request.At,FillAt=c.Fill.At,
                    Original=before.Public(),Alternative=after.Public(),RecoveredConditionalAuthority=before.Quote is null&&after.Quote is not null,
                    ConditionalLiquidationEstimateAtOriginalRequest=after.Quote is {} q?(decimal?)Net(c,q):null,
                    RecordedLaterExitNetEur=c.Closed.NetEur,NoImmediateFillClaim=true,NoPortfolioCounterfactualClaim=true,
                    FxDependencies=original.CurrencyGraph.Select(p=>new{p.Symbol,p.BaseAsset,p.QuoteAsset,
                        Authority=original.DirectAuthorityAt(p.Symbol,c.Request.At)}).ToArray()});
            }
            var filled=c.Fill.Quotes.Single(x=>x.Symbol==c.Closed.Symbol);
            Check(Net(c,filled)==c.Closed.NetEur,"FORENSIC_RECORDED_EXIT_NET_RECONCILIATION");
            if(c.Closed.Reason=="FORECAST_MONETARY_TARGET_REACHED"&&c.Closed.NetEur<=0m)
            {
                Check(requested is not null,"FORENSIC_TARGET_REQUEST_QUOTE_REQUIRED");
                decimal req=Net(c,requested!);
                decimal movement=c.Open.Side*c.Closed.Units*((c.Open.Side>0?requested!.Bid:requested!.Ask)-c.Open.ExecutionPrice);
                decimal actualMovement=c.Open.Side*c.Closed.Units*(c.Fill.ExecutionPrice-c.Open.ExecutionPrice);
                decimal priceEffect=Converted(filled,actualMovement)-Converted(filled,movement);
                decimal fxEffect=Converted(filled,movement)-Converted(requested!,movement);
                decimal feeEffect=NativeFundedLedger.Fee(requested!,c.Closed.Units,-c.Open.Side)-c.Fill.FeeEur;
                target.Add(new{c.Book,Position=c.Closed.PositionId,c.Closed.Symbol,Side=c.Open.Side,c.Closed.Units,
                    c.Open.At,RequestAt=c.Request.At,FillAt=c.Fill.At,RequestToFillMs=c.Fill.At-c.Request.At,
                    RequestNetEur=req,RecordedNetEur=c.Closed.NetEur,PriceMovementEffectEur=priceEffect,FxEffectEur=fxEffect,
                    ExitFeeEffectEur=feeEffect,FiniteDecimalReassociationResidualEur=c.Closed.NetEur-req-priceEffect-fxEffect-feeEffect,
                    Cause=req>0?"REQUEST_TO_FILL_TRANSITION_ERASED_POSITIVE_NET":movement>0?"COSTS_EXCEEDED_PRICE_MOVE_AT_REQUEST":"TARGET_PRICE_NOT_PROFIT_FROM_ORIGINAL_ENTRY",
                    InitialProtocolSegment=c.Open.At<1728950400000?"PREFIX_PRE_BID_FILL_CORRECTION":"CONTINUATION_CORRECTED_BID_BASIS",
                    ExactRetunedTargetOperatorNotPersistedInOriginalLedger=true,OriginalEntryFeesAlreadyBooked=c.Open.FeeEur});
            }
        }
        Check(unknown["ENTRY_AND_PROTECTION"].Cases==224&&unknown["ECONOMIC_MANAGEMENT"].Cases==203&&
            target.Count==37,"FORENSIC_COMPLETE_AUDITED_CASE_COUNTS");
        Write(Path.Combine(output,"source-unknown-cases.json"),result);
        Write(Path.Combine(output,"nonpositive-target-cases.json"),target);
        var budgets=new List<object>();
        foreach(var group in Read<FrozenBooks[]>(Path.Combine(work,"late-waits.json")))
        {
            Check(group.Summary.OpenPositions==0&&group.Summary.PendingIntents==0&&group.Summary.LiquidationEquityEur==group.Summary.CashEur,
                "FORENSIC_FLAT_LATE_WAIT_BOOK");
            var rows=new List<object>();
            foreach(var r in group.LateWait)
            {
                Check(r.At>group.LastClosedAt&&r.Units==0&&r.Decision=="WAIT_COMMON_CAPITAL"&&r.NetPerUnit>0&&r.RiskPerUnit>0&&r.UnitMargin>0,
                    "FORENSIC_LATE_WAIT_IDENTITY");
                var c=original.TermsBy[r.Symbol].Terms.Contract;decimal equity=group.Summary.CashEur,peak=group.Summary.ObservedPeakEur;
                decimal global=.299m*peak-(peak-equity),individual=.10m*equity,budget=Math.Min(global,individual),margin=.70m*equity;
                decimal minRisk=c.MinimumUnits*r.RiskPerUnit,minMargin=c.MinimumUnits*r.UnitMargin;
                decimal max=Math.Min(c.MaximumUnits,Math.Min(budget/r.RiskPerUnit,margin/r.UnitMargin));
                Check(max<c.MinimumUnits,"FORENSIC_LATE_WAIT_EXACT_ZERO_VOLUME_RECONCILIATION");
                rows.Add(new{r.Symbol,r.H,r.At,CashEur=equity,PeakEur=peak,GlobalHeadroomEur=global,IndividualRiskCapEur=individual,
                    AvailableRiskEur=budget,AvailableMarginEur=margin,MinimumUnits=c.MinimumUnits,StepUnits=c.VolumeStepUnits,MaximumUnits=c.MaximumUnits,
                    MinimumRiskEur=minRisk,MinimumMarginEur=minMargin,GlobalRiskInsufficient=minRisk>global,
                    IndividualRiskInsufficient=minRisk>individual,MarginInsufficient=minMargin>margin,ContractMaximumInsufficient=c.MaximumUnits<c.MinimumUnits,
                    HeldRiskEur=0m,PendingRiskEur=0m,PendingMarginEur=0m,r.NetPerUnit,SourceCostsIncludedInOriginalNetAndRisk=true,
                    EarlierHeldReservationOperandsNotAssumed=true,HistoricalTermsCertified=false});
            }
            Write(Path.Combine(output,group.Book+"-late-wait-gates.json"),rows);
            budgets.Add(new{group.Book,Rows=rows.Count,group.LastClosedAt,ExactZeroVolumeReconciled=true,
                NoCapitalOrPeakReset=true,NoNewAdmissionSimulated=true});
        }
        Write(Path.Combine(output,"summary.json"),new{Study="OWNER_ANNUAL_MONETARY_CAUSES_1",OriginalQuoteComparisons=comparisons,
            ExactOriginalQuotesMatched=matches,UnknownCases=unknown.Select(x=>new{Book=x.Key,x.Value.Cases,x.Value.Recovered}).ToArray(),
            NonpositiveTargetCases=target.Count,LateWaitBooks=budgets,StrategiesReplayed=0,Orders=0,CloudActivated=false,
            HistoricalBrokerAuthorityCertified=false,PortfolioCounterfactualEvaluated=false,IndependentConfirmation=false});
        return 0;
    }
    sealed partial class EnvironmentData
    {
        public EnvironmentData(string work,bool alternative):this(work){M=M with{AllowAlternativeFx=alternative};}
    }
}
