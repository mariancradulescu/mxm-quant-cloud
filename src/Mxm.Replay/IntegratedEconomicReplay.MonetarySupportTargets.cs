using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    sealed partial class EerProtectionTape
    {
        public sealed record ThresholdEvidence(long At,decimal Low,decimal High,bool CoverageComplete,bool AmbiguousTimestamp);
        public ThresholdEvidence? FirstSideThreshold(string symbol,bool bid,bool lower,decimal level,long from,long until)
        {
            var side=Side(symbol,bid);
            foreach(var e in side.Events(from,until))
            {
                if(lower?e.Low/100000m<=level:e.High/100000m>=level)
                    return new(e.At,e.Low/100000m,e.High/100000m,side.Covers(from,e.At),e.Low!=e.High);
            }
            return null;
        }
    }
    static void SConservedTickTargets(EerInput input,EerProtectionTape tape,string bookPath,string riskPath,string selectionPath,string dir)
    {
        Directory.CreateDirectory(dir);
        var book=JsonSerializer.Deserialize<NFrozenBook>(File.ReadAllBytes(bookPath),Json)!;
        var raw=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
        var original=new EerEvidence(input);
        var equity=new List<object>();int recovered=0;
        var heldIndex=book.Closed;
        using var selection=JsonDocument.Parse(File.ReadAllBytes(selectionPath));
        var sides=selection.RootElement.EnumerateArray().Where(r=>r.GetProperty("Model").GetString()=="NET_CONTEXT")
            .ToDictionary(r=>(r.GetProperty("At").GetInt64(),r.GetProperty("Symbol").GetString()!,r.GetProperty("H").GetInt32()),
                r=>r.GetProperty("Side").GetInt32());
        var entries=heldIndex.ToDictionary(f=>f.PositionId,f=>{
            var identity=NPositionOrigin(f.PositionId);int side=sides[identity];
            var market=input.Markets.Single(m=>m.Market.Name==f.Symbol);
            var decision=NCurrent(original,market,identity.At,2,side)??throw new InvalidDataException("SUPPORT_TICK_FROZEN_OPEN_AUTHORITY_UNKNOWN");
            var fill=NCurrent(original,market,f.OpenedAt,2,side)??throw new InvalidDataException("SUPPORT_TICK_FROZEN_OPEN_FILL_AUTHORITY_UNKNOWN");
            var exit=NCurrent(original,market,f.ClosedAt,2,side,heldExit:true)??throw new InvalidDataException("SUPPORT_TICK_FROZEN_CLOSE_FILL_AUTHORITY_UNKNOWN");
            decimal slip=decision.LiquidationSlippagePerSide??0m;
            var bridge=NBridge(fill,exit,side,f.Units,slip,exit.LiquidationSlippagePerSide??0m,-f.FinancingEur);
            if(Math.Abs(bridge.Net-f.NetEur)>1e-15m)throw new InvalidDataException("SUPPORT_TICK_FROZEN_ENTRY_IDENTITY");
            return (Side:side,Price:NativeExecutableEconomics.EntryPrice(fill,side,slip));
        });
        foreach(var point in book.Curve.Where(p=>p.GetProperty("ConditionalEquityEur").ValueKind==JsonValueKind.Null))
        {
            long at=point.GetProperty("At").GetInt64();
            var held=heldIndex.Where(f=>f.OpenedAt<=at&&at<f.ClosedAt).ToArray();
            if(held.Length!=point.GetProperty("Held").GetInt32())throw new InvalidDataException("SUPPORT_TICK_EQUITY_EXACT_ROSTER");
            var receipts=held.Select(f=>new{f.PositionId,Mark=raw.InspectHeldMark(f.Symbol,at,1m,true)}).ToArray();
            bool all=receipts.All(r=>r.Mark.Quote is not null)&&point.GetProperty("FundingKnown").GetBoolean();
            decimal? eq=null;
            if(all)
            {
                decimal floating=0m;
                foreach(var f in held)
                {
                    var q=receipts.Single(r=>r.PositionId==f.PositionId).Mark.Quote!;
                    var entry=entries[f.PositionId];
                    decimal px=NativeExecutableEconomics.ExitPrice(entry.Side>0?q.Bid:q.Ask,entry.Side,q.LiquidationSlippagePerSide??0m);
                    floating+=NativeFundedLedger.ConvertQuote(q,entry.Side*f.Units*(px-entry.Price))-NativeFundedLedger.Fee(q,f.Units,-entry.Side);
                }
                eq=point.GetProperty("CashEur").GetDecimal()+floating;recovered++;
            }
            equity.Add(new{At=at,Held=held.Length,AllHeldMarksSupported=all,Receipts=receipts,
                ConditionalEquity=eq,EquityLowerBound=(decimal?)null,PriorPeakUpperBound=(decimal?)null,
                OriginalCash=point.GetProperty("CashEur").GetDecimal(),FrozenEntryIdentityVerified=true,
                ConditionalMarkNotExecutableFill=true});
        }
        File.WriteAllBytes(Path.Combine(dir,"tick-equity-58.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Population=equity.Count,AllHeldMarkClocks=recovered,ConditionallyReconciledEquity=recovered,Rows=equity,
            Original1160Rescanned=false,NewSource="ORIGINAL_HASH_BOUND_VERIFIED_PROTECTION_TAPE",
            GlobalDrawdownCertified=false},Json));
        using var risks=JsonDocument.Parse(File.ReadAllBytes(riskPath));
        var riskRows=new List<object>();
        foreach(var row in risks.RootElement.EnumerateArray())
        {
            string id=row.GetProperty("PositionId").GetString()!;
            var f=book.Closed.Single(c=>c.PositionId==id);
            int side=row.GetProperty("Side").GetInt32();string symbol=f.Symbol;
            decimal stop=row.GetProperty("stop").GetDecimal(),target=row.GetProperty("target").GetDecimal();
            var adverse=tape.FirstSideThreshold(symbol,side>0,side>0,stop,f.OpenedAt+1,f.ClosedAt);
            var favorable=tape.FirstSideThreshold(symbol,side>0,side<0,target,f.OpenedAt+1,f.ClosedAt);
            long? first=adverse is null?favorable?.At:favorable is null?adverse.At:Math.Min(adverse.At,favorable.At);
            string firstKind=first is null?"NO_OBSERVED_THRESHOLD":adverse?.At==favorable?.At?"SAME_TIMESTAMP_ORDER_UNKNOWN":
                adverse?.At==first?"ADVERSE":"FAVORABLE";
            long? fillAt=null;LedgerQuote? quote=null;
            var market=input.Markets.Single(m=>m.Market.Name==symbol);
            if(first is long trigger)
            {
                foreach(long at in tape.ObservedQuoteClocks(symbol,trigger+1,f.ClosedAt))
                {
                    quote=SCurrent(new EerEvidence(input){ValuationTape=tape},tape,market,at,2,side,out _,heldExit:true);
                    if(quote is null)continue;
                    fillAt=at;break;
                }
            }
            riskRows.Add(new{f.PositionId,f.OpenedAt,f.ClosedAt,Side=side,stop,target,Adverse=adverse,Favorable=favorable,
                FirstObservedKind=firstKind,FirstObservedAt=first,
                FirstLaterExecutableModelQuoteAt=fillAt,LaterQuote=quote,
                ExecutableModelExit=quote is null?(decimal?)null:NativeExecutableEconomics.ExitPrice(side>0?quote.Bid:quote.Ask,side,quote.LiquidationSlippagePerSide??0m),
                OriginalRequestAt=row.GetProperty("RequestAt").GetInt64(),
                OriginalActualExit=row.GetProperty("ActualExit").GetDecimal(),
                ActualBrokerFillCertified=false,ExactFillAtThresholdAssumed=false,
                MissingEarlierCoverageDoesNotCertifyFirstTouch=true,SimultaneousIntratimestampOrderInferred=false});
        }
        File.WriteAllBytes(Path.Combine(dir,"tick-risk-us500.json"),JsonSerializer.SerializeToUtf8Bytes(riskRows,Json));
    }
}
