using System.Text.Json;
using Mxm.Core;

internal static class AnnualH1Predictive
{
    const string Study="OWNER_ANNUAL_H1_ADAPTIVE_PREDICTION_1";
    const long Day=86400000L,Hour=3600000L,Offset=15000L;
    record Input(string Study,string SourceSha256,long From,long Until,NativeSourceSeries[] Series);
    record Forecast(long At,long LatestTrainingAt,decimal Mean,decimal PositiveProbability);
    record Pair(long AvailableAt,decimal Local,decimal Expanding,decimal Actual);
    sealed class Daily
    {
        public int N; public decimal Sum,Positive,XX,XY;
        public void Add(decimal y){N++;Sum+=y;Positive+=y>0m?1m:0m;}
        public void Add(Pair p){N++;decimal x=p.Expanding-p.Local;XX+=x*x;XY+=x*(p.Actual-p.Local);}
    }
    sealed class Score
    {
        public int N;public decimal Squared,Absolute,Brier,Signed,Weight;
        public void Add(Forecast f,decimal y,decimal w)
        {
            N++;decimal d=f.Mean-y;Squared+=d*d;Absolute+=Math.Abs(d);
            decimal e=f.PositiveProbability-(y>0m?1m:0m);Brier+=e*e;
            Signed+=Math.Sign(f.Mean)*y;Weight+=w;
        }
    }
    static decimal Blend(IEnumerable<Daily> days)
    {
        decimal xx=0m,xy=0m;
        foreach(var d in days){if(d.N==0)continue;xx+=d.XX/d.N;xy+=d.XY/d.N;}
        return xx<=0m?0m:Math.Clamp(xy/xx,0m,1m);
    }
    static Forecast Native(NativePartialPriceForecast f,long at)=>new(at,f.LatestAvailableAt,f.Mean,f.PositiveProbability);
    static Forecast Mix(Forecast local,Forecast expanding,decimal w)
        =>new(local.At,Math.Max(local.LatestTrainingAt,expanding.LatestTrainingAt),
            (1m-w)*local.Mean+w*expanding.Mean,(1m-w)*local.PositiveProbability+w*expanding.PositiveProbability);
    static void Check(bool value,string error){if(!value)throw new InvalidDataException(error);}
    public static int Main(string[] args)
    {
        if(args is ["--check"])
        {
            var a=new Daily();a.Add(new Pair(100,0,1,1));
            var b=new Daily();b.Add(new Pair(200,0,1,-1));b.Add(new Pair(201,0,1,-1));
            Check(Blend(new[]{a})==1m&&Blend(new[]{a,b})==0m,"ANNUAL_BLEND_DAY_BALANCE");
            Check(Mix(new(300,100,0,.2m),new(300,200,2,.8m),.25m)==new Forecast(300,200,.5m,.35m),"ANNUAL_MIX_IDENTITY");
            PeerStateStudy.SelfTest();Console.WriteLine("ANNUAL_H1_ADAPTIVE_LITERAL_PASS");return 0;
        }
        bool peer=args.Length==3&&args[0]=="--peer";if(peer)args=args.Skip(1).ToArray();
        Check(args.Length==2,"ANNUAL_PREDICTIVE_ARGUMENTS");
        var input=JsonSerializer.Deserialize<Input>(File.ReadAllBytes(args[0]))!;
        Check(input.Study==Study&&input.SourceSha256=="e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9"&&
            input.From==1727740800000L&&input.Until==1759276800000L&&input.Series.Length==13&&
            input.Series.Select(s=>s.Symbol).Distinct().Count()==13&&input.Series.Sum(s=>s.Bars.Length)==78605&&
            input.Series.All(s=>s.AssetClass is null&&s.Bars.All(b=>b.OpenAt>=input.From&&b.CloseAt<=input.Until&&b.CloseAt-b.OpenAt==Hour&&
                b.Low>0m&&b.Open>=b.Low&&b.Close>=b.Low&&b.High>=Math.Max(b.Open,b.Close)&&b.TickVolume>=0)&&
                s.Bars.Zip(s.Bars.Skip(1)).All(x=>x.First.CloseAt<=x.Second.OpenAt)),"ANNUAL_PREDICTIVE_SOURCE_IDENTITY");
        if(peer)return PeerStateStudy.Run(input.Series,input.From,input.Until,input.SourceSha256,args[1]);
        var panel=new NativePartialPricePanel(input.Series);
        var daily=new Dictionary<(string Symbol,int H,string Target,string Model,long Day),Score>();
        var census=new List<object>();var forecasts=new List<object>();
        foreach(var series in input.Series)
        {
            var states=series.Bars.Select(b=>panel.State(series.Symbol,b.CloseAt,b.CloseAt+Offset)).OfType<NativePartialPriceState>().ToArray();
            foreach(int h in new[]{1,2})
            {
                // Labels may be indexed in advance, but never passed to any fit
                // until their own observed close strictly precedes the fit clock.
                var rows=states.Where(s=>s.Origin+h*Hour<=input.Until)
                    .Select(s=>new NativePartialPriceRow(s,panel.Label(s,h,s.Origin+h*Hour))).ToArray();
                foreach(var target in new[]{NativePriceComponent.Endpoint,NativePriceComponent.Favorable,NativePriceComponent.Adverse})
                {
                    var historyDays=new Dictionary<long,Daily>();var feedbackDays=new Dictionary<long,Daily>();
                    var pending=new Queue<Pair>();int k=0,request=0,supported=0,scored=0,known=0,adaptive=0;
                    long day=-1,latest=0,latestFeedback=0;decimal? expandingMean=null,expandingProbability=null;decimal weight=0m;
                    for(int i=0;i<rows.Length;i++)
                    {
                        var state=rows[i].State;long at=state.Origin+Offset;request++;
                        long cutoff=at/Day*Day;
                        if(day!=cutoff)
                        {
                            day=cutoff;
                            while(k<rows.Length&&rows[k].Label.AvailableAt<cutoff)
                            {
                                var prior=rows[k++];if(prior.Label.Value(target) is not decimal y)continue;
                                long d=prior.Label.AvailableAt/Day;
                                if(!historyDays.TryGetValue(d,out var tally))historyDays.Add(d,tally=new());
                                tally.Add(y);latest=Math.Max(latest,prior.Label.AvailableAt);
                            }
                            while(pending.TryPeek(out var pair)&&pair.AvailableAt<cutoff)
                            {
                                pending.Dequeue();long d=pair.AvailableAt/Day;
                                if(!feedbackDays.TryGetValue(d,out var tally))feedbackDays.Add(d,tally=new());
                                tally.Add(pair);latestFeedback=Math.Max(latestFeedback,pair.AvailableAt);
                            }
                            expandingMean=historyDays.Count>=3?historyDays.Values.Average(d=>d.Sum/d.N):null;
                            expandingProbability=historyDays.Count>=3?historyDays.Values.Average(d=>d.Positive/d.N):null;
                            weight=Blend(feedbackDays.Values);
                        }
                        // Exactly the conserved 72-row local/empirical method
                        // remains a reference, not a limit on the full expert.
                        var history=rows.Skip(Math.Max(0,i-74)).Take(Math.Min(i,74));
                        var local=NativePartialPriceModel.Estimate(history,state,at,target,0,0,NativePartialHistorySelection.HistoricalRaw72);
                        var prior72=NativePartialPriceModel.Estimate(history,state,at,target,-1,0,NativePartialHistorySelection.HistoricalRaw72);
                        if(local is not null&&prior72 is not null&&expandingMean.HasValue&&expandingProbability.HasValue)
                        {
                            Check(local.Samples==prior72.Samples&&local.LatestAvailableAt==prior72.LatestAvailableAt&&
                                local.LatestAvailableAt<at&&latest<cutoff&&latestFeedback<cutoff,"ANNUAL_PREDICTIVE_CAUSAL_SUPPORT");
                            var l=Native(local,at);var p=Native(prior72,at);
                            var full=new Forecast(at,latest,expandingMean.Value,expandingProbability.Value);var mix=Mix(l,full,weight);
                            supported++;if(weight>0m)adaptive++;
                            forecasts.Add(new{series.Symbol,H=h,Target=target.ToString(),At=at,
                                Local=l,Empirical72=p,Expanding=full,Adaptive=mix,ExpandingWeight=weight,
                                LatestFeedbackAt=latestFeedback,FeedbackDays=feedbackDays.Count,FullHistoryDays=historyDays.Count});
                            // Score only after all predictions at this clock are
                            // frozen. The feedback queue enforces later maturity.
                            if(rows[i].Label.Value(target) is decimal actual)
                            {
                                scored++;
                                foreach(var f in new[]{("LOCAL72",l,0m),("EMPIRICAL72",p,0m),("EXPANDING_EMPIRICAL",full,1m),("ADAPTIVE_BLEND",mix,weight)})
                                {
                                    var key=(series.Symbol,h,target.ToString(),f.Item1,at/Day);
                                    if(!daily.TryGetValue(key,out var tally))daily.Add(key,tally=new());
                                    tally.Add(f.Item2,actual,f.Item3);
                                }
                                pending.Enqueue(new(rows[i].Label.AvailableAt,l.Mean,full.Mean,actual));
                            }
                        }
                        if(rows[i].Label.Value(target).HasValue)known++;
                    }
                    census.Add(new{series.Symbol,H=h,Target=target.ToString(),Requested=request,KnownLabels=known,
                        CommonForecasts=supported,CommonScored=scored,AdaptiveWeightPositive=adaptive});
                }
            }
        }
        var result=daily.Select(x=>new{x.Key.Symbol,x.Key.H,x.Key.Target,x.Key.Model,x.Key.Day,x.Value.N,
            Mse=x.Value.Squared/x.Value.N,Mae=x.Value.Absolute/x.Value.N,Brier=x.Value.Brier/x.Value.N,
            SignedNormalizedPrice=x.Value.Signed/x.Value.N,ExpandingWeight=x.Value.Weight/x.Value.N}).ToArray();
        foreach(var g in result.GroupBy(x=>(x.Symbol,x.H,x.Target,x.Day)))
            Check(g.Count()==4&&g.Select(x=>x.N).Distinct().Count()==1,"ANNUAL_PREDICTIVE_MATCHED_SCORING");
        var overall=result.GroupBy(x=>(x.H,x.Target,x.Model)).Select(g=>new{g.Key.H,g.Key.Target,g.Key.Model,
            Days=g.Select(x=>x.Day).Distinct().Count(),Observations=g.Sum(x=>x.N),
            DaySymbolBalancedMse=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Mse)),
            DaySymbolBalancedMae=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Mae)),
            DaySymbolBalancedBrier=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Brier)),
            DaySymbolBalancedSignedNormalizedPrice=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.SignedNormalizedPrice)),
            MeanExpandingWeight=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.ExpandingWeight))}).ToArray();
        Check(overall.Length==24&&overall.All(x=>x.Observations>0),"ANNUAL_PREDICTIVE_NONEMPTY");
        Directory.CreateDirectory(args[1]);
        var json=new JsonSerializerOptions{WriteIndented=false};
        File.WriteAllBytes(Path.Combine(args[1],"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study,SourceSha256=input.SourceSha256,InputBars=input.Series.Sum(x=>x.Bars.Length),InputSymbols=input.Series.Length,
            input.From,input.Until,Overall=overall,Coverage=census,LocalOnly=true,RelationalAssetClassesNotWitnessedInThisArchive=true,
            Normalization="LOCAL_TRUE_RANGE_NOT_EUR_OR_R",SameSupport=true,FullMaturePrefixExpert=true,
            BlendFit="DAY_BALANCED_PAIRED_SQUARED_ERROR_STRICTLY_PRIOR_COMPLETED_DAYS",OriginalPoliciesReplayed=0,
            SourceBrokerRequests=0,Orders=0,PortfolioEvaluated=false,IndependentConfirmation=false,CloudActivated=false},json));
        File.WriteAllBytes(Path.Combine(args[1],"daily.json"),JsonSerializer.SerializeToUtf8Bytes(result,json));
        // Derived causal forecasts only; do not publish account identifiers,
        // raw OHLC, exact source ticks or individual realized outcome labels.
        using(var stream=File.Create(Path.Combine(args[1],"forecast-receipts.json.gz")))
        using(var gzip=new System.IO.Compression.GZipStream(stream,System.IO.Compression.CompressionLevel.Fastest))
            JsonSerializer.Serialize(gzip,forecasts,json);
        return 0;
    }
}
