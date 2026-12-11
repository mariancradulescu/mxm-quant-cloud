using System.Text.Json;
using Mxm.Core;

internal static class IndependentFeatureStudy
{
    const string Study="OWNER_INDEPENDENT_FEATURE_CONSUMPTION_1";
    const long H=3_600_000L,D=86_400_000L,Offset=15_000L;
    static readonly int[] Features={1,3,5,6,7,8};
    record Input(string Study,string Source,string SourceSha256,NativeSourceSeries[] Series);
    sealed class Coverage { public int Requested,FeatureKnown,NewFeatureKnown,Supported,NewSupported,KnownLabel,Matched,NewMatched; }
    sealed class Loss
    {
        public int N;public decimal BaseMse,NewMse,BaseMae,NewMae,BaseBrier,NewBrier,BaseSigned,NewSigned;
        public void Add(NativeIndependentPriceForecast a,NativeIndependentPriceForecast b,decimal y)
        {
            N++;decimal x=a.Mean-y,z=b.Mean-y;
            BaseMse+=x*x;NewMse+=z*z;BaseMae+=Math.Abs(x);NewMae+=Math.Abs(z);
            decimal p=a.PositiveProbability-(y>0m?1m:0m),q=b.PositiveProbability-(y>0m?1m:0m);
            BaseBrier+=p*p;NewBrier+=q*q;BaseSigned+=Math.Sign(a.Mean)*y;NewSigned+=Math.Sign(b.Mean)*y;
        }
    }
    static void Need(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    public static int Main(string[] args)
    {
        // Strict deserializer shared with the actual evaluator. Preflight
        // writes only to the protected working directory; no prediction.
        if(args.Length==3&&args[0]=="--contract-roundtrip")
        {
            try
            {
                var probe=JsonSerializer.Deserialize<Input>(File.ReadAllBytes(args[1]))!;
                if(probe is null||probe.Series is null||probe.Series.Any(x=>x.Bars is null))return 2;
                File.WriteAllBytes(args[2],JsonSerializer.SerializeToUtf8Bytes(probe));
                return 0;
            }
            catch(JsonException){return 2;}
        }
        Need(args.Length==2,"INDEPENDENT_FEATURE_ARGS");
        var input=JsonSerializer.Deserialize<Input>(File.ReadAllBytes(args[0]))!;
        int bars=input.Series.Sum(s=>s.Bars.Length);
        Need(input.Study==Study&&((input.Source=="CURRENT_EXPOSED"&&bars==113818&&
            input.SourceSha256=="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4")||
            (input.Source=="EARLIER_13W_EXPOSED"&&bars==10964&&
            input.SourceSha256=="a3bc3a335d35484a2ee77d0d11e703a181cf2576c5e3c30f46426a0aec9e3119"))&&
            input.Series.Select(s=>s.Symbol).Distinct().Count()==input.Series.Length,"INDEPENDENT_FEATURE_SOURCE");
        var panel=new NativePartialPricePanel(input.Series);
        var legacy=new NativePartialPricePanel(input.Series,NativePriceFeatureAvailability.HistoricalCoupledV1);
        var coverage=new Dictionary<(string Symbol,int Horizon,int Feature),Coverage>();
        var score=new Dictionary<(string Symbol,int Horizon,int Feature,string Cohort,long Day),Loss>();
        long parity=0,statesCount=0;
        foreach(var series in input.Series)
        {
            var states=series.Bars.OrderBy(b=>b.CloseAt).Select(b=>panel.State(series.Symbol,b.CloseAt,b.CloseAt+Offset))
                .OfType<NativePartialPriceState>().ToArray();
            statesCount+=states.Length;
            var old=states.ToDictionary(s=>s.Origin,s=>legacy.State(s.Symbol,s.Origin,s.Origin+Offset)!);
            Need(old.Values.All(s=>s is not null),"INDEPENDENT_FEATURE_LEGACY_STATE");
            foreach(int horizon in new[]{1,2})
            {
                var history=states.Select(s=>new NativePartialPriceRow(s,panel.Label(s,horizon,s.Origin+horizon*H))).ToArray();
                foreach(int feature in Features)
                {
                    int support=1|(1<<feature);var queue=new Queue<NativePartialPriceRow>();int cursor=0;
                    var c=new Coverage();coverage.Add((series.Symbol,horizon,feature),c);
                    for(int i=0;i<history.Length;i++)
                    {
                        var state=history[i].State;long at=state.Origin+Offset;c.Requested++;
                        while(cursor<i&&history[cursor].Label.AvailableAt<at)
                        {
                            var row=history[cursor++];
                            if(!NativeIndependentPriceModel.Supports(row.State,support)||!row.Label.Endpoint.HasValue)continue;
                            queue.Enqueue(row);if(queue.Count>72)queue.Dequeue();
                        }
                        if(history[i].Label.Endpoint.HasValue)c.KnownLabel++;
                        if(!NativeIndependentPriceModel.Supports(state,support))continue;
                        c.FeatureKnown++;
                        bool gained=old[state.Origin].Features[feature] is null;
                        if(gained)c.NewFeatureKnown++;
                        var a=NativeIndependentPriceModel.Estimate(queue,state,at,NativePriceComponent.Endpoint,1,support,72,16,3);
                        var b=NativeIndependentPriceModel.Estimate(queue,state,at,NativePriceComponent.Endpoint,support,support,72,16,3);
                        Need((a is null)==(b is null),"INDEPENDENT_FEATURE_MATCHED_SUPPORT");
                        if(i%257==0)
                        {
                            Need(b==NativeIndependentPriceModel.Estimate(history.Take(i),state,at,NativePriceComponent.Endpoint,
                                support,support,72,16,3),"INDEPENDENT_FEATURE_QUEUE_PREFIX_PARITY");parity++;
                        }
                        if(a is null||b is null)continue;
                        Need(a.Samples==b.Samples&&a.Days==b.Days&&a.LatestAvailableAt==b.LatestAvailableAt&&
                            a.LatestAvailableAt<at,"INDEPENDENT_FEATURE_CAUSAL_MATCH");
                        c.Supported++;if(gained)c.NewSupported++;
                        if(history[i].Label.Endpoint is not decimal actual)continue;
                        c.Matched++;if(gained)c.NewMatched++;
                        var key=(series.Symbol,horizon,feature,gained?"V2_NEW_COLUMN":"PREVIOUSLY_KNOWN_COLUMN",at/D);
                        if(!score.TryGetValue(key,out var loss))score.Add(key,loss=new());
                        loss.Add(a,b,actual);
                    }
                }
            }
        }
        var daily=score.Select(x=>new{x.Key.Symbol,x.Key.Horizon,x.Key.Feature,x.Key.Cohort,x.Key.Day,x.Value.N,
            BaseMse=x.Value.BaseMse/x.Value.N,CandidateMse=x.Value.NewMse/x.Value.N,
            BaseMae=x.Value.BaseMae/x.Value.N,CandidateMae=x.Value.NewMae/x.Value.N,
            BaseBrier=x.Value.BaseBrier/x.Value.N,CandidateBrier=x.Value.NewBrier/x.Value.N,
            BaseSignedPrice=x.Value.BaseSigned/x.Value.N,CandidateSignedPrice=x.Value.NewSigned/x.Value.N}).ToArray();
        var counts=coverage.Select(x=>new{x.Key.Symbol,x.Key.Horizon,x.Key.Feature,x.Value.Requested,x.Value.FeatureKnown,
            x.Value.NewFeatureKnown,x.Value.Supported,x.Value.NewSupported,x.Value.KnownLabel,x.Value.Matched,x.Value.NewMatched}).ToArray();
        var overall=daily.GroupBy(x=>(x.Horizon,x.Feature,x.Cohort)).Select(g=>new{g.Key.Horizon,g.Key.Feature,g.Key.Cohort,
            Observations=g.Sum(x=>x.N),Days=g.Select(x=>x.Day).Distinct().Count(),
            BaseMse=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.BaseMse)),
            CandidateMse=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.CandidateMse)),
            BaseMae=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.BaseMae)),
            CandidateMae=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.CandidateMae)),
            BaseBrier=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.BaseBrier)),
            CandidateBrier=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.CandidateBrier)),
            BaseSignedPrice=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.BaseSignedPrice)),
            CandidateSignedPrice=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.CandidateSignedPrice))}).ToArray();
        Need(parity>0&&daily.Length>0&&daily.Sum(x=>x.N)==counts.Sum(x=>x.Matched),"INDEPENDENT_FEATURE_NONEMPTY_MATCHED");
        Directory.CreateDirectory(args[1]);
        var json=new JsonSerializerOptions{WriteIndented=true};
        File.WriteAllBytes(Path.Combine(args[1],"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study,input.Source,input.SourceSha256,
            Bars=bars,States=statesCount,Features,FullPrefixParityChecks=parity,MatchedSupport=true,
            ReferenceMatureWindow=72,ReferenceMinimumRows=16,ReferenceMinimumDays=3,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            PortfolioEvaluated=false,EconomicAdvantageCertified=false,IndependentConfirmation=false,Coverage=counts,Overall=overall},json));
        File.WriteAllBytes(Path.Combine(args[1],"daily.json"),JsonSerializer.SerializeToUtf8Bytes(daily,json));
        return 0;
    }
}
