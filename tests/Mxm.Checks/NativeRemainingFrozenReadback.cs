using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

// Reads conserved conditional modeled execution facts. No strategy is run,
// no order is submitted, and ex-post outcomes never become decision inputs.
public static class NativeRemainingFrozenReadback
{
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true,
        NumberHandling=JsonNumberHandling.AllowReadingFromString,WriteIndented=true};
    sealed record Fill(string Id,string Kind,long At,decimal Price,int Side,decimal Units,
        decimal Stop,decimal Target,decimal ReservedRisk,long RequestedAt,LedgerQuote Quote);
    sealed record Book(string Policy,int Cost,Fill[] Fills,LedgerClosedFragment[] Closed);
    sealed record Row(string Identity,string Symbol,int Side,decimal Units,long OpenedAt,long ClosedAt,
        decimal CurrentLifetimeNetAtFill,decimal ConditionalStopLifetimeNet,
        decimal ConditionalStopIncrementalDownside,decimal StoredLifetimeReserveAtFill,
        decimal ClosedNet,decimal ReconstructedNet,decimal NetDelta,
        decimal RealizedIncrementalDownsideFromFillLiquidation,decimal FinalFundingDebit,
        bool ClosedNetExceedsStoredReserve,bool StopProjectionIsNotLossBound);

    public static void Run(string frozenRoot,string output)
    {
        Directory.CreateDirectory(output);
        var books=new List<object>();
        foreach(string source in new[]{"CURRENT_EXPOSED","EARLIER_13W_EXPOSED"})
        foreach(string model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"})
        foreach(string variant in new[]{"RISK","UTILITY_RISK"})
        foreach(int cost in new[]{0,2})
        {
            string policy=model+"_"+variant;
            string name="book-"+policy+"-S"+cost+".json";
            var book=JsonSerializer.Deserialize<Book>(File.ReadAllBytes(Path.Combine(frozenRoot,source,name)),Json)
                ??throw new InvalidDataException("MISSING_FROZEN_BOOK");
            if(book.Policy!=policy||book.Cost!=cost)throw new InvalidDataException("FROZEN_BOOK_IDENTITY");
            var opens=book.Fills.Where(x=>x.Kind=="OPEN_FILL").ToDictionary(x=>x.Id,StringComparer.Ordinal);
            var closes=book.Fills.Where(x=>x.Kind=="CLOSE_FILL").ToDictionary(x=>x.Id,StringComparer.Ordinal);
            if(book.Closed.Length!=closes.Count)throw new InvalidDataException("FROZEN_CLOSE_CARDINALITY");
            var rows=new List<Row>();
            var unknown=new List<object>();
            foreach(var fragment in book.Closed)
            {
                if(!opens.TryGetValue(fragment.PositionId,out var entry)||!closes.TryGetValue(fragment.PositionId,out var exit)||
                    entry.Quote.Symbol!=fragment.Symbol||exit.Quote.Symbol!=fragment.Symbol||
                    entry.At!=fragment.OpenedAt||exit.At!=fragment.ClosedAt||entry.At>=exit.At||
                    entry.Side!=exit.Side||entry.Units!=fragment.Units||exit.Units!=fragment.Units||
                    !fragment.CompletesRoundTrip||entry.Quote.At!=entry.At||exit.Quote.At!=exit.At)
                    throw new InvalidDataException("FROZEN_POSITION_FILL_IDENTITY/"+fragment.PositionId);
                int side=entry.Side;
                decimal entrySlip=side*(entry.Price-(side>0?entry.Quote.Ask:entry.Quote.Bid)),
                    exitSlip=side*((side>0?exit.Quote.Bid:exit.Quote.Ask)-exit.Price);
                if(side is not (1 or -1)||entrySlip<0m||exitSlip<0m||entry.Stop<=0m||
                    entry.Quote.Bid<=0m||entry.Quote.Ask<entry.Quote.Bid||
                    exit.Quote.Bid<=0m||exit.Quote.Ask<exit.Quote.Bid||
                    entry.Quote.EurCredit<=0m||entry.Quote.EurDebit<entry.Quote.EurCredit||
                    exit.Quote.EurCredit<=0m||exit.Quote.EurDebit<exit.Quote.EurCredit)
                {unknown.Add(new{fragment.PositionId,Reason="MONETARY_QUOTE_OR_SLIPPAGE_UNSUPPORTED"});continue;}
                // Ledger's exact original fallback is the recorded entry slippage.
                decimal markSlip=entry.Quote.LiquidationSlippagePerSide??entrySlip;
                decimal current=NativeExecutableEconomics.EstimateNet(entry.Quote,entry.Quote,side,entry.Units,
                    entry.Price,side>0?entry.Quote.Bid:entry.Quote.Ask,markSlip);
                decimal stop=NativeExecutableEconomics.EstimateNet(entry.Quote,entry.Quote,side,entry.Units,
                    entry.Price,entry.Stop,markSlip);
                decimal net=NativeExecutableEconomics.EstimateNet(entry.Quote,exit.Quote,side,entry.Units,
                    entry.Price,side>0?exit.Quote.Bid:exit.Quote.Ask,exitSlip)-fragment.FinancingEur;
                var stopRisk=NativeRemainingActionEconomics.RebaseLifetimeDifference(current,stop);
                var actualRisk=NativeRemainingActionEconomics.RebaseLifetimeDifference(current,fragment.NetEur);
                rows.Add(new(fragment.PositionId,fragment.Symbol,side,entry.Units,entry.At,exit.At,current,stop,
                    stopRisk.AdditionalDownsideEur,entry.ReservedRisk,fragment.NetEur,net,net-fragment.NetEur,
                    actualRisk.AdditionalDownsideEur,fragment.FinancingEur,-fragment.NetEur>entry.ReservedRisk,true));
            }
            string rowFile=source+"-"+policy+"-S"+cost+".json";
            File.WriteAllText(Path.Combine(output,rowFile),JsonSerializer.Serialize(new{Source=source,Policy=policy,
                Cost=cost,Rows=rows,Unknown=unknown,NoCounterfactualFills=true,HistoricalOutcomesUsedForDecisions=false},Json));
            books.Add(new{Source=source,Policy=policy,Cost=cost,Closed=book.Closed.Length,Supported=rows.Count,
                Unknown=unknown.Count,NetMismatches=rows.Count(x=>Math.Abs(x.NetDelta)>.000000001m),
                MaximumAbsoluteNetDelta=rows.Count==0?(decimal?)null:rows.Max(x=>Math.Abs(x.NetDelta)),
                StoredReserveOverrunsAfterReconciliation=rows.Count(x=>x.ClosedNetExceedsStoredReserve),
                OriginalClosedGross=book.Closed.Sum(x=>x.GrossEur),OriginalClosedNet=book.Closed.Sum(x=>x.NetEur),
                ReconstructedClosedNet=rows.Sum(x=>x.ReconstructedNet),
                OriginalGrossAndNetUnchanged=true,RowsFile=rowFile,
                CurrentLifetimeAtFillSum=rows.Sum(x=>x.CurrentLifetimeNetAtFill),
                ConditionalStopLifetimeLossSum=rows.Sum(x=>Math.Max(0m,-x.ConditionalStopLifetimeNet)),
                ConditionalStopIncrementalDownsideSum=rows.Sum(x=>x.ConditionalStopIncrementalDownside),
                RealizedIncrementalDownsideSum=rows.Sum(x=>x.RealizedIncrementalDownsideFromFillLiquidation),
                StopProjectionFutureFundingAndGapUnpriced=true,
                NoComparisonOfFullPortfolioAlternativePolicies=true});
        }
        File.WriteAllText(Path.Combine(output,"summary.json"),JsonSerializer.Serialize(new{
            Study="OWNER_NATIVE_REMAINING_FROZEN_READBACK_1",FrozenCommit="c567ee491a321b7c730650254f45aecb0aa03f82",
            Books=books,OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,Orders=0,SourceBrokerRequests=0,
            CloudActivated=false,IndependentConfirmation=false,ContinuousDrawdownCertified=false,
            ActualBrokerExecutionCertified=false,FullEconomicManagementEffectCertified=false},Json));
    }
}
