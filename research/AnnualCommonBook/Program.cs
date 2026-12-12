using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;
internal static class AnnualCommonBook
{
    const string Study="OWNER_ANNUAL_COMMON_BOOK_ADMISSION_BRIDGE_1";
    const long Hour=3600000L,Offset=15000L;
    record Manifest(string Study,long From,long Until,string H1,string M15,string Forecasts,string Ticks,Dictionary<string,string> Hashes);
    record Input(string Study,string SourceSha256,long From,long Until,NativeSourceSeries[] Series);
    record Forecast(long At,long LatestTrainingAt,decimal Mean,decimal PositiveProbability);
    record Frozen(string Symbol,int H,string Target,long At,Forecast Adaptive,long LatestFeedbackAt);
    record Side(string Symbol,string SideName,long From,long Until,long[][] Values,long[][] Coverage,bool AllResponsesComplete);
    record RawSide(string Symbol,string Side,long From,long Until,long[][] Values,long[][] Coverage,bool AllResponsesComplete);
    static string Hash(string file)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
    static void Check(bool value,string reason){if(!value)throw new InvalidDataException(reason);}
    static (long? At,long? Value,string Status) Point(RawSide side,long at)
    {
        if(at<side.From||at>=side.Until)return(null,null,"OUTSIDE_INTEGRATED_SEED_DAY_NOT_SOURCE_UNAVAILABLE");
        var a=side.Values;int lo=0,hi=a.Length;
        while(lo<hi){int mid=(lo+hi)/2;if(a[mid][0]<=at)lo=mid+1;else hi=mid;}
        if(lo==0)return(null,null,"NO_PRIOR_OBSERVATION_IN_INTEGRATED_INPUT");
        int index=lo-1;long stamp=a[index][0],value=a[index][1];
        for(int i=index-1;i>=0&&a[i][0]==stamp;i--)if(a[i][1]!=value)return(null,null,"CONFLICTING_TIMESTAMP");
        if(at-stamp>30000L)return(null,null,"STALE_OBSERVATION");
        bool covered=side.Coverage.OrderBy(x=>x[0]).Aggregate((Through:stamp-1,Started:false),
            (state,x)=>x[0]<=state.Through+1&&x[1]>=stamp?(Math.Max(state.Through,x[1]),true):state).Through>=at;
        return covered?(stamp,value,"SUPPORTED_SOURCE_POINT"):(null,null,"SOURCE_INTERVAL_UNWITNESSED");
    }
    static void WriteShards<T>(string output,string prefix,IEnumerable<T> rows)
    {
        var index=new List<object>();int part=0;
        foreach(var chunk in rows.Chunk(2048))
        {
            string file=prefix+"-"+(part++).ToString("D5")+".json";string path=Path.Combine(output,file);
            File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(chunk));
            index.Add(new{File=file,Rows=chunk.Length,Sha256=Hash(path)});
        }
        File.WriteAllBytes(Path.Combine(output,prefix+"-index.json"),JsonSerializer.SerializeToUtf8Bytes(index));
    }
    public static int Main(string[] args)
    {
        if(args is ["--proof"])
        {
            var s=new RawSide("S","BID",1,100,new[]{new long[]{1,10},new long[]{2,20},new long[]{2,21}},new[]{new long[]{1,99}},true);
            Check(Point(s,3).Status=="CONFLICTING_TIMESTAMP","ANNUAL_POINT_CONFLICT");
            Check(Point(s,101).Status=="OUTSIDE_INTEGRATED_SEED_DAY_NOT_SOURCE_UNAVAILABLE","ANNUAL_POINT_SCOPE");
            var proofBook=new NativeUnifiedPortfolioEngine("JOINT");
            proofBook.Advance(new(15_000,Array.Empty<Ucp1MarketFrame>()));
            var before=proofBook.ModelSummary;proofBook=NativeUnifiedPortfolioEngine.Restore(proofBook.Checkpoint());
            Check(before==proofBook.ModelSummary&&before.CashEur==300m,"ANNUAL_SHARED_BOOK_RESTORE");
            Console.WriteLine("ANNUAL_INCREMENTAL_SCOPE_AND_CONTINUOUS_BOOK_PROOF_PASS");return 0;
        }
        Check(args.Length==2,"ANNUAL_BRIDGE_ARGUMENTS");
        var m=JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(args[0]))!;
        Check(m.Study==Study&&m.From==1727740800000L&&m.Until==1759276800000L,"ANNUAL_BRIDGE_SCOPE");
        foreach(var file in new[]{m.H1,m.M15,m.Forecasts,m.Ticks})Check(m.Hashes.TryGetValue(file,out var h)&&Hash(file)==h,"ANNUAL_INPUT_HASH");
        var h1=JsonSerializer.Deserialize<Input>(File.ReadAllBytes(m.H1))!;
        var m15=JsonSerializer.Deserialize<Input>(File.ReadAllBytes(m.M15))!;
        Check(h1.Series.Length==13&&h1.Series.Sum(s=>s.Bars.Length)==78605&&m15.Series.Length==13&&
            m15.Series.Sum(s=>s.Bars.Length)==313593&&h1.From==m.From&&h1.Until==m.Until,"ANNUAL_BAR_CENSUS");
        foreach(var series in h1.Series.Concat(m15.Series))
            Check(series.Bars.All(b=>b.Low>0m&&b.Open>=b.Low&&b.Close>=b.Low&&b.High>=Math.Max(b.Open,b.Close)&&
                b.TickVolume>=0&&b.OpenAt>=m.From&&b.CloseAt<=m.Until)&&series.Bars.Zip(series.Bars.Skip(1)).All(x=>x.First.CloseAt<=x.Second.OpenAt),
                "ANNUAL_CLOSED_BAR_ORDER");
        Frozen[] forecasts;
        using(var stream=File.OpenRead(m.Forecasts))
        using(var gzip=new GZipStream(stream,CompressionMode.Decompress))
            forecasts=JsonSerializer.Deserialize<Frozen[]>(gzip)!;
        Check(forecasts.All(f=>f.At>=m.From&&f.At<m.Until&&f.Adaptive.At==f.At&&f.Adaptive.LatestTrainingAt<f.At&&
            f.LatestFeedbackAt<f.At/86400000L*86400000L&&(f.H is 1 or 2)&&(f.Target is "Endpoint" or "Favorable" or "Adverse")),
            "ANNUAL_FROZEN_FORECAST_CAUSALITY");
        var byClock=forecasts.GroupBy(f=>f.At).ToDictionary(g=>g.Key,g=>g.ToArray());
        var sides=JsonSerializer.Deserialize<RawSide[]>(File.ReadAllBytes(m.Ticks))!;
        Check(sides.Length==26&&sides.Sum(s=>s.Values.Length)==1622421,"ANNUAL_TICK_SEED_CENSUS");
        foreach(var side in sides)Check(side.Values.All(t=>t.Length==2&&t[0]>=side.From&&t[0]<side.Until&&t[1]>0)&&
            side.Values.Zip(side.Values.Skip(1)).All(x=>x.First[0]<=x.Second[0]),"ANNUAL_TICK_SEED_ORDER");
        var ticks=sides.ToDictionary(s=>(s.Symbol,s.Side));
        var engine=new NativeUnifiedPortfolioEngine("JOINT");var curve=new List<Ucp1CurvePoint>();
        var decisions=new List<object>();var months=new List<object>();var quoteStatus=new Dictionary<string,int>();
        int priorMonth=-1,restarts=0;long clocks=0,knownQuotes=0,indications=0;
        for(long at=m.From+Offset;at<m.Until;at+=Hour)
        {
            int month=DateTimeOffset.FromUnixTimeMilliseconds(at).Month;
            if(month!=priorMonth)
            {
                if(priorMonth!=-1)
                {
                    var before=engine.ModelSummary;
                    engine=NativeUnifiedPortfolioEngine.Restore(engine.Checkpoint());
                    Check(before==engine.ModelSummary,"ANNUAL_MONTH_RESTORE_MONEY_OR_EVENT_CHAIN");
                    restarts++;
                }
                priorMonth=month;
            }
            // No executable monetary frame is invented from informational bars.
            var result=engine.Advance(new(at,Array.Empty<Ucp1MarketFrame>()){ContextualH1Sources=h1.Series});
            var book=result.ModelBook;
            Check(book.CashEur==300m&&book.OpenPositions==0&&book.PendingIntents==0&&book.CompleteRoundTrips==0,
                "ANNUAL_UNSUPPORTED_MONEY_MUST_NOT_CREATE_EXPOSURE");
            curve.Add(new(at,book.CashEur,book.LiquidationEquityEur,book.UsedMarginEur,0,0,0){PlannedAggregateRiskEur=0m});clocks++;
            if(byClock.TryGetValue(at,out var events))
            foreach(var group in events.GroupBy(f=>(f.Symbol,f.H)))
            {
                var endpoint=group.SingleOrDefault(f=>f.Target=="Endpoint");
                if(endpoint is null)continue;
                indications++;
                var bid=Point(ticks[(endpoint.Symbol,"BID")],at);var ask=Point(ticks[(endpoint.Symbol,"ASK")],at);
                bool quote=bid.Value.HasValue&&ask.Value.HasValue&&bid.Value<=ask.Value;
                string status=quote?"SUPPORTED_SOURCE_POINT_BOTH_SIDES":bid.Status!="SUPPORTED_SOURCE_POINT"?bid.Status:ask.Status;
                quoteStatus[status]=quoteStatus.GetValueOrDefault(status)+1;
                if(quote)knownQuotes++;
                decisions.Add(new{endpoint.Symbol,Horizon=endpoint.H,At=at,PriceDirection=Math.Sign(endpoint.Adaptive.Mean),
                    endpoint.Adaptive.LatestTrainingAt,endpoint.LatestFeedbackAt,Components=group.Select(f=>f.Target).OrderBy(x=>x).ToArray(),
                    ExecutablePointQuoteKnown=quote,BidWitnessAt=bid.At,AskWitnessAt=ask.At,
                    HistoricalMonetaryContractKnown=false,HistoricalMarginKnown=false,HistoricalFinancingAuthorityKnown=false,
                    HistoricalDirectionalFxKnown=false,ProtectionPathIntegrated=false,
                    Decision="WAIT_UNINTEGRATED_MONETARY_AUTHORITY",FinancialAdmission=false,
                    PriceDirectionIsNotEconomicTradeSignal=true,QuoteStatus=status});
            }
            if(at+Hour>=m.Until||DateTimeOffset.FromUnixTimeMilliseconds(at+Hour).Month!=month)
                months.Add(new{Month=DateTimeOffset.FromUnixTimeMilliseconds(at).ToString("yyyy-MM"),At=at,book.CashEur,
                    book.EventChainHash,book.OpenPositions,book.PendingIntents,ContinuousInitialCapitalEur=300m,CapitalReset=false});
        }
        var summary=engine.ModelSummary;
        var fitness=NativeCommonBookFitness.Evaluate(new(300m,summary,curve.ToArray(),engine.CompleteModelTrips,
            Array.Empty<string>(),false,false,(int)clocks),new(m.From,m.Until,h1.Series.Select(s=>s.Symbol).ToArray(),Hour,Offset));
        Directory.CreateDirectory(args[1]);
        var json=new JsonSerializerOptions{WriteIndented=false};
        File.WriteAllBytes(Path.Combine(args[1],"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study,m.From,m.Until,
            H1Bars=78605,M15Bars=313593,TickSeedRecords=1622421,ClockCount=clocks,PriceIndications=indications,
            SourcePointQuotesKnown=knownQuotes,QuoteStatuses=quoteStatus,MonthlyContinuity=months,MonthlyRestores=restarts,
            FinalCashEur=summary.CashEur,QualifiedPortfolioNetEur=(decimal?)null,FinancialIntents=0,
            AnnualSourceCalendarTraversed=true,IntegratedMonetaryAdmissionEvaluated=false,InitialBridgeOnly=true,
            AnnualEconomicQualification=false,HistoricalMonetaryTermsIntegrated=false,AllAnnualTicksConsumed=false,
            KnownAnnualEstateTickRows=524180558,NativeCommonBookFitness=fitness,
            OriginalForecastsRefitted=false,SourceBrokerRequests=0,Orders=0,CloudActivated=false,IndependentConfirmation=false},json));
        WriteShards(args[1],"admission-readiness",decisions);
        WriteShards(args[1],"cash-clock-path",curve);
        return 0;
    }
}
