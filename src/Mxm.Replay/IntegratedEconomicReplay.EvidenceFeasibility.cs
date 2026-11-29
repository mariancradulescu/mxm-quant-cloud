using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed class FeasibilitySample
    {
        public int Scheduled,Quoted,Monetary,Context,Funded,Feasible,Positive;
        public List<decimal> Spread=new(),SpreadFraction=new(),Amplitude=new(),Cost=new(),Risk=new(),Margin=new(),Ratio=new(),Activity=new();
        public int ZeroSpread,NonzeroSpread,SameTimestamp,ZeroSameTimestamp,ZeroDifferentTimestamp;
        public int PositiveWithNonzeroMatchedQuote,PositiveWithZeroMatchedQuote,PositiveWithoutMatchedQuote;
        public List<decimal> QuoteSideSkewMs=new(),NonzeroSpreads=new(),SameTimestampSpreads=new();
        public HashSet<long> Days=new();
        public static decimal? Quantile(List<decimal> values,decimal fraction)
        {
            if(values.Count==0)return null;
            values.Sort();
            return values[(int)Math.Floor((values.Count-1)*fraction)];
        }
        public object Report()=>new {Scheduled,Quoted,Monetary,Context,Funded,Feasible,Positive,ObservedDays=Days.Count,
            MedianSpreadQuote=Quantile(Spread,.5m),P90SpreadQuote=Quantile(Spread,.9m),
            ZeroSpread,NonzeroSpread,SameTimestamp,ZeroSameTimestamp,ZeroDifferentTimestamp,
            MedianQuoteSideSkewMs=Quantile(QuoteSideSkewMs,.5m),P90QuoteSideSkewMs=Quantile(QuoteSideSkewMs,.9m),
            MedianNonzeroSpreadQuote=Quantile(NonzeroSpreads,.5m),MedianSameTimestampSpreadQuote=Quantile(SameTimestampSpreads,.5m),
            PositiveWithNonzeroMatchedQuote,PositiveWithZeroMatchedQuote,PositiveWithoutMatchedQuote,
            ExecutableZeroSpreadCertified=false,
            MedianSpreadFraction=Quantile(SpreadFraction,.5m),P90SpreadFraction=Quantile(SpreadFraction,.9m),
            MedianH1RangeEurAtMinimum=Quantile(Amplitude,.5m),MedianRoundTripCostAndCarryCeilingEur=Quantile(Cost,.5m),
            MedianStopRiskEur=Quantile(Risk,.5m),MedianMarginEur=Quantile(Margin,.5m),
            MedianRangeToCost=Quantile(Ratio,.5m),MedianObservedM5TickCount=Quantile(Activity,.5m)};
    }
    public static int RunEvidenceFeasibility(string protocolPath,string sourcePath,string reportPath,string protectionDirectory)
    {
        var p=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(protocolPath),Json)!;
        EerInput input;
        using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        if(p.Start!=input.Start||p.End!=input.End||p.EvidenceManifestSha256!=input.EvidenceManifestSha256||
            p.SourceProtocolSha256!=input.ProtocolSha256||p.SelectionFrom>=p.EvaluationFrom)
            throw new InvalidDataException("FEASIBILITY_SOURCE_BINDING");
        var streams=input.Markets.ToDictionary(m=>m.Market.Name,m=>new EerStream(m),StringComparer.Ordinal);
        var samples=streams.Keys.ToDictionary(x=>x,x=>new FeasibilitySample(),StringComparer.Ordinal);
        var tape=new EerProtectionTape(protectionDirectory);
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,MinimumFundingHorizonMs=3_600_000L};
        string scenario=EerHash(FactorialFileSha(protocolPath)+"|FEASIBILITY_SELECTION_ONLY");
        const decimal capital=300m;
        for(long at=p.SelectionFrom+EurOffset;at<p.EvaluationFrom;at+=EurStep)
        {
            source.BeginHistoricalClock();
            foreach(var (symbol,stream) in streams)
            {
                var row=samples[symbol];
                if(stream.Source.ScheduledClocks is not { } calendar||Array.BinarySearch(calendar,at)<0)continue;
                row.Scheduled++;
                var raw=source.At(symbol,at);
                bool witnessedQuote=false;
                if(raw is not null&&raw.Bid>0m&&raw.Ask>=raw.Bid&&raw.BidAt<=at&&raw.AskAt<=at&&
                    at-raw.BidAt<=30000L&&at-raw.AskAt<=30000L)
                {
                    row.Quoted++;row.Spread.Add(raw.Ask-raw.Bid);
                    witnessedQuote=raw.BidAt>0&&raw.AskAt>0;
                    decimal spread=raw.Ask-raw.Bid;
                    if(spread==0m)row.ZeroSpread++;
                    else{row.NonzeroSpread++;row.NonzeroSpreads.Add(spread);}
                    row.QuoteSideSkewMs.Add(Math.Abs(raw.BidAt-raw.AskAt));
                    if(raw.BidAt==raw.AskAt)
                    {
                        row.SameTimestamp++;row.SameTimestampSpreads.Add(spread);
                        if(spread==0m)row.ZeroSameTimestamp++;
                    }
                    else if(spread==0m)row.ZeroDifferentTimestamp++;
                    row.SpreadFraction.Add((raw.Ask-raw.Bid)/((raw.Ask+raw.Bid)/2m));
                    row.Days.Add(at/86_400_000L);
                }
                if(source.Frame(stream,at,scenario,0m,general:true) is not { } frame)continue;
                row.Monetary++;
                var q=frame.Quote;decimal units=frame.Contract.MinimumUnits;
                if(units<=0m||NativeEconomicMechanisms.Window(frame,NativeBarTimeframe.H1,at) is not { } h)continue;
                row.Context++;
                decimal range=h.Bars.Skip(1).Select((v,i)=>Math.Max(v.High-v.Low,
                    Math.Max(Math.Abs(v.High-h.Bars[i].Close),Math.Abs(v.Low-h.Bars[i].Close)))).Average();
                if(range<=0m)continue;
                row.Amplitude.Add(range*units*q.EurDebit);
                if(frame.M5.Length>0)row.Activity.Add(frame.M5[^1].TickVolume);
                bool funded=false,feasible=false,positive=false;
                foreach(int side in new[]{1,-1})
                {
                    decimal? carry=NativePortfolioFunding.OfferDebit(frame,side,units,at,scenario);
                    var margins=frame.EurMargins?.Where(x=>x.Side==side&&x.Units==units).Take(2).ToArray();
                    if(carry is not decimal debit||margins is not {Length:1})continue;
                    funded=true;
                    decimal entry=NativeExecutableEconomics.EntryPrice(q,side,0m),exit=side>0?q.Bid:q.Ask;
                    decimal cost=Math.Max(0m,-NativeExecutableEconomics.EstimateNet(q,q,side,units,entry,exit,0m))+debit;
                    decimal risk=-NativeExecutableEconomics.EstimateNet(q,q,side,units,entry,exit-side*.75m*range,0m)+debit;
                    decimal margin=margins[0].MarginEur;
                    row.Cost.Add(cost);row.Risk.Add(risk);row.Margin.Add(margin);
                    if(cost>0m)row.Ratio.Add(range*units*q.EurDebit/cost);
                    if(risk<=0m||risk>capital*NativePendingCapitalGate.MaximumTradeStopFraction||
                        !NativePendingCapitalGate.StopAdjustedMarginFits(capital,margin,risk))continue;
                    feasible=true;
                    if(NativeEconomicMechanisms.TransitionPayoff(frame,at,side,units,cost,"H1") is {NetLowerEur:>0m,GrossLowerEur:>0m})positive=true;
                }
                if(funded)row.Funded++;if(feasible)row.Feasible++;
                if(positive)
                {
                    row.Positive++;
                    // Price equality alone does not certify simultaneous or executable quotes.
                    if(witnessedQuote&&raw is not null&&q.Bid==raw.Bid&&q.Ask==raw.Ask)
                    {
                        if(raw.Ask>raw.Bid)row.PositiveWithNonzeroMatchedQuote++;
                        else row.PositiveWithZeroMatchedQuote++;
                    }
                    else row.PositiveWithoutMatchedQuote++;
                }
            }
        }
        var result=new {Study="OWNER_SELECTION_FEASIBILITY_1",From=p.SelectionFrom,ThroughExclusive=p.EvaluationFrom,
            SourceSha256=FactorialFileSha(sourcePath),ProtocolSha256=FactorialFileSha(protocolPath),
            Scope="EXPOSED_SELECTION_CLOCKS_ONLY; CONDITIONAL_DATED_TERMS; OBSERVED_QUOTE_ACTIVITY_NOT_MARKET_LIQUIDITY; H1_RANGE_AND_0.75_RANGE_STOP_PROXY",
            Markets=samples.Select(x=>new {Symbol=x.Key,Metrics=x.Value.Report(),Availability=streams[x.Key].Counts}).ToArray(),
            Orders=0,CloudActivated=false,PortfolioQualification=false};
        File.WriteAllBytes(reportPath,JsonSerializer.SerializeToUtf8Bytes(result,Json));
        return 0;
    }
}
