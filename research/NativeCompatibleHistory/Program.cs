using System.Text.Json;
using Mxm.Core;

internal static class NativeCompatibleHistory
{
    const long Hour=3_600_000L,Day=86_400_000L,Offset=15_000L;
    const string Study="OWNER_NATIVE_PARTIAL_COMPATIBLE_HISTORY_2";
    record Input(string Study,string SourceSha256,long From,long Until,NativeSourceSeries[] Series);
    sealed class Census
    {
        public int Requested,Known,RawSupported,ValidSupported,NewSupport,LostSupport,Common,ChangedMean,ChangedSign;
    }
    sealed class Loss
    {
        public int N;
        public decimal Mse,Mae,Brier,SignedPrice;
        public void Add(NativePartialPriceForecast f,decimal actual)
        {
            N++;decimal e=f.Mean-actual;Mse+=e*e;Mae+=Math.Abs(e);
            decimal p=f.PositiveProbability-(actual>0m?1m:0m);Brier+=p*p;SignedPrice+=Math.Sign(f.Mean)*actual;
        }
    }
    static void Need(bool b,string code){if(!b)throw new InvalidDataException(code);}
    static int Main(string[] args)
    {
        Need(args.Length==2,"COMPATIBLE_ARGS");
        var input=JsonSerializer.Deserialize<Input>(File.ReadAllBytes(args[0]))!;
        Need(input.Study=="OWNER_ANNUAL_H1_ADAPTIVE_PREDICTION_1"&&
            input.SourceSha256=="e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9"&&
            input.From==1727740800000L&&input.Until==1759276800000L&&input.Series.Length==13&&
            input.Series.Sum(s=>s.Bars.Length)==78605&&input.Series.Select(s=>s.Symbol).Distinct().Count()==13,
            "COMPATIBLE_SOURCE");
        var panel=new NativePartialPricePanel(input.Series);
        var census=new Dictionary<(string Symbol,int H,string Target,int Mask,int Expert),Census>();
        var score=new Dictionary<(string Symbol,int H,string Target,int Mask,int Expert,long Day,string Method),Loss>();
        long parity=0;
        foreach(var series in input.Series)
        {
            var states=series.Bars.OrderBy(b=>b.CloseAt).Select(b=>panel.State(series.Symbol,b.CloseAt,b.CloseAt+Offset))
                .OfType<NativePartialPriceState>().ToArray();
            foreach(int h in new[]{1,2})
            {
                var history=states.Where(s=>s.Origin+h*Hour<=input.Until)
                    .Select(s=>new NativePartialPriceRow(s,panel.Label(s,h,s.Origin+h*Hour))).ToArray();
                foreach(var target in Enum.GetValues<NativePriceComponent>())
                foreach(int mask in new[]{0,3})
                {
                    if(h==1&&target==NativePriceComponent.ObservedBarExtremaOrder)continue;
                    var compatible=new Queue<NativePartialPriceRow>();int cursor=0;
                    for(int i=0;i<history.Length;i++)
                    {
                        var state=history[i].State;long at=state.Origin+Offset;
                        while(cursor<i&&history[cursor].Label.AvailableAt<at)
                        {
                            var row=history[cursor++];
                            if(!NativePartialPriceModel.Supports(row.State,mask)||!row.Label.Value(target).HasValue)continue;
                            compatible.Enqueue(row);if(compatible.Count>72)compatible.Dequeue();
                        }
                        var raw=history.Skip(Math.Max(0,i-74)).Take(Math.Min(i,74));
                        foreach(int expert in new[]{-1,mask})
                        {
                            var key=(series.Symbol,h,target.ToString(),mask,expert);
                            if(!census.TryGetValue(key,out var c))census.Add(key,c=new());
                            c.Requested++;
                            var a=NativePartialPriceModel.Estimate(raw,state,at,target,expert,mask,NativePartialHistorySelection.HistoricalRaw72);
                            var b=NativePartialPriceModel.Estimate(compatible,state,at,target,expert,mask);
                            // Test the efficient mature-prefix queue against the
                            // untruncated causal native selector on real inputs.
                            if(i%128==0){Need(b==NativePartialPriceModel.Estimate(history.Take(i),state,at,target,expert,mask),
                                "COMPATIBLE_NATIVE_PREFIX_PARITY");parity++;}
                            if(a is not null)c.RawSupported++;
                            if(b is not null)c.ValidSupported++;
                            if(a is null&&b is not null)c.NewSupport++;
                            if(a is not null&&b is null)c.LostSupport++;
                            Need((a is null||a.LatestAvailableAt<at)&&(b is null||b.LatestAvailableAt<at),"COMPATIBLE_CLOCK");
                            if(history[i].Label.Value(target) is not decimal actual)continue;
                            c.Known++;
                            if(a is null||b is null)continue;
                            c.Common++;
                            if(a.Mean!=b.Mean)c.ChangedMean++;
                            if(Math.Sign(a.Mean)!=Math.Sign(b.Mean))c.ChangedSign++;
                            foreach(var (method,f) in new[]{("HISTORICAL_RAW72",a),("COMPATIBLE72",b)})
                            {
                                var k=(series.Symbol,h,target.ToString(),mask,expert,at/Day,method);
                                if(!score.TryGetValue(k,out var v))score.Add(k,v=new());
                                v.Add(f,actual);
                            }
                        }
                    }
                }
            }
        }
        var daily=score.Select(x=>new{x.Key.Symbol,x.Key.H,x.Key.Target,x.Key.Mask,x.Key.Expert,x.Key.Day,x.Key.Method,x.Value.N,
            Mse=x.Value.Mse/x.Value.N,Mae=x.Value.Mae/x.Value.N,Brier=x.Value.Brier/x.Value.N,SignedPrice=x.Value.SignedPrice/x.Value.N}).ToArray();
        Need(daily.GroupBy(x=>(x.Symbol,x.H,x.Target,x.Mask,x.Expert,x.Day)).All(g=>g.Count()==2&&g.Select(x=>x.N).Distinct().Count()==1),"COMPATIBLE_COMMON_SUPPORT");
        var overall=daily.GroupBy(x=>(x.H,x.Target,x.Mask,x.Expert,x.Method)).Select(g=>new{g.Key.H,g.Key.Target,g.Key.Mask,g.Key.Expert,g.Key.Method,
            Observations=g.Sum(x=>x.N),Days=g.Select(x=>x.Day).Distinct().Count(),
            Mse=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Mse)),Mae=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Mae)),
            Brier=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Brier)),SignedPrice=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.SignedPrice))}).ToArray();
        var coverage=census.GroupBy(x=>(x.Key.H,x.Key.Target,x.Key.Mask,x.Key.Expert)).Select(g=>new{g.Key.H,g.Key.Target,g.Key.Mask,g.Key.Expert,
            Requested=g.Sum(x=>x.Value.Requested),Known=g.Sum(x=>x.Value.Known),RawSupported=g.Sum(x=>x.Value.RawSupported),
            ValidSupported=g.Sum(x=>x.Value.ValidSupported),NewSupport=g.Sum(x=>x.Value.NewSupport),LostSupport=g.Sum(x=>x.Value.LostSupport),
            Common=g.Sum(x=>x.Value.Common),ChangedMean=g.Sum(x=>x.Value.ChangedMean),ChangedSign=g.Sum(x=>x.Value.ChangedSign)}).ToArray();
        Need(parity>0&&overall.Length>0&&coverage.All(x=>x.ValidSupported-x.RawSupported==x.NewSupport-x.LostSupport),"COMPATIBLE_NONEMPTY");
        Directory.CreateDirectory(args[1]);
        File.WriteAllBytes(Path.Combine(args[1],"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study,SourceSha256=input.SourceSha256,
            Bars=78605,Symbols=13,FullPrefixParityChecks=parity,Coverage=coverage,Overall=overall,
            OriginalPoliciesReplayed=0,OriginalAdaptiveForecastsRefitted=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            PortfolioEvaluated=false,IndependentConfirmation=false,RelationalMasksNotEvaluatedWithoutAssetClass=true,SameSupport=true}));
        foreach(var row in coverage)Console.WriteLine("COMPATIBLE_COVERAGE "+JsonSerializer.Serialize(row));
        foreach(var row in overall)Console.WriteLine("COMPATIBLE_RESULT "+JsonSerializer.Serialize(row));
        return 0;
    }
}
