using System.IO.Compression;
using System.Text.Json;
using Mxm.Core;

internal static partial class AnnualM15Incremental
{
    const string Study="OWNER_ANNUAL_M15_INCREMENTAL_PREDICTION_1";
    const long Day=86_400_000L,Hour=3_600_000L,Offset=15_000L;
    const string H1Sha="e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9";
    const string M15Sha="4b326edf6997ac70e91846d4db2fd643cad2e477a0fd2faf238da02129998659";
    sealed record Input(string Study,string SourceSha256,long From,long Until,NativeSourceSeries[] Series);
    sealed record Forecast(long At,long LatestTrainingAt,decimal Mean,decimal PositiveProbability);
    sealed record Receipt(string Symbol,int H,string Target,long At,Forecast Adaptive,long LatestFeedbackAt);
    sealed class Score
    {
        internal int N,SignChanges;
        internal decimal Squared,Absolute,Signed;
        internal void Add(decimal pred,decimal actual,decimal baseline)
        {N++;decimal e=pred-actual;Squared+=e*e;Absolute+=Math.Abs(e);Signed+=Math.Sign(pred)*actual;
            if(Math.Sign(pred)!=Math.Sign(baseline))SignChanges++;}
    }
    sealed class Group
    {
        internal long Last,DayCutoff=-1;
        internal int Receipts,ShapeSupported,Known,Common,NewSign;
        internal readonly Queue<NativeM15ResidualFeedback> Pending=new();
        internal readonly NativeM15ResidualLearning Learner=new();
        internal NativeM15ResidualFit? Fit;
        internal void Advance(long at)
        {
            Need(at>Last,"M15_RECEIPT_CHRONOLOGY");Last=at;Receipts++;
            long cutoff=at/Day*Day;
            if(cutoff==DayCutoff)return;
            DayCutoff=cutoff;
            while(Pending.TryPeek(out var f)&&f.AvailableAt<cutoff)
            {Pending.Dequeue();Learner.Observe(f,cutoff);}
            Fit=Learner.Fit(cutoff);
        }
    }
    static void Need(bool b,string code){if(!b)throw new InvalidDataException(code);}
    static Input Read(string p)=>JsonSerializer.Deserialize<Input>(File.ReadAllBytes(p))!;
    static decimal Bound(decimal v,NativePriceComponent target)=>target==NativePriceComponent.Endpoint?v:Math.Max(0m,v);
    static void Check()
    {
        const long q=900_000L,at=Day+4*q;
        var a=new[]{new NativeClosedMarketBar(Day,Day+q,100m,102m,99m,101m,1),
            new NativeClosedMarketBar(Day+q,Day+2*q,101m,103m,100m,102m,1),
            new NativeClosedMarketBar(Day+2*q,Day+3*q,102m,104m,101m,103m,1),
            new NativeClosedMarketBar(Day+3*q,at,103m,105m,103m,105m,1)};
        var h=new NativeClosedMarketBar(Day,at,100m,105m,99m,105m,4);
        var book=a.ToDictionary(b=>b.CloseAt);
        Need(NativeM15ResidualFeature.Read(h,6m,at+1,book)==1m/6m,"M15_FEATURE_VALUE");
        Need(NativeM15ResidualFeature.Read(h,6m,at,book) is null&&
            NativeM15ResidualFeature.Read(h with{High=106m},6m,at+1,book) is null,"M15_FEATURE_CLOCK_AND_IDENTITY");
        book.Remove(at);
        Need(NativeM15ResidualFeature.Read(h,6m,at+1,book) is null,"M15_FEATURE_MISSING");
        var learner=new NativeM15ResidualLearning();
        for(int d=1;d<=3;d++)for(int i=0;i<6;i++)
        {long o=d*Day+10+i*10;decimal x=i%2==0?-1m:1m;learner.Observe(new(o,o+1,x,2m+3m*x),4*Day);}
        var fit=learner.Fit(4*Day);
        Need(fit is {Rows:18,Days:3,Bias:2m,MeanShape:0m}&&fit.Slope>0m&&fit.Correction(1m)>fit.Bias,"M15_RESIDUAL_LITERAL");
        bool rejected=false;try{learner.Observe(new(4*Day-1,4*Day,1m,999m),4*Day);}
        catch(ArgumentException){rejected=true;}
        Need(rejected,"M15_FUTURE_FEEDBACK_REJECTED");
        Console.WriteLine("M15_NATIVE_CAUSAL_LITERAL_PASS");
    }
    public static async Task<int> Main(string[] args)
    {
        if(args is ["--check"]){Check();return 0;}
        if(args is ["--native-multiframe",var h,var q,var output])return NativeMultiframe(h,q,output);
        Need(args.Length==4,"M15_ARGS");
        var h1=Read(args[0]);var m15=Read(args[1]);
        Need(h1.Study=="OWNER_ANNUAL_H1_ADAPTIVE_PREDICTION_1"&&m15.Study==Study&&
            h1.SourceSha256==H1Sha&&m15.SourceSha256==M15Sha&&
            h1.From==1727740800000L&&h1.Until==1759276800000L&&h1.From==m15.From&&h1.Until==m15.Until&&
            h1.Series.Length==13&&m15.Series.Length==13&&
            h1.Series.Sum(s=>s.Bars.Length)==78605&&m15.Series.Sum(s=>s.Bars.Length)==313593&&
            h1.Series.Select(s=>s.Symbol).Order().SequenceEqual(m15.Series.Select(s=>s.Symbol).Order()),"M15_SOURCE_BINDING");
        var panel=new NativePartialPricePanel(h1.Series);
        var hours=h1.Series.ToDictionary(s=>s.Symbol,s=>s.Bars.ToDictionary(b=>b.CloseAt),StringComparer.Ordinal);
        var quarters=m15.Series.ToDictionary(s=>s.Symbol,s=>s.Bars.ToDictionary(b=>b.CloseAt),StringComparer.Ordinal);
        var groups=new Dictionary<(string Symbol,int H,string Target),Group>();
        var scores=new Dictionary<(string Symbol,int H,string Target,long Day,string Method),Score>();
        using var stream=File.OpenRead(args[2]);using var zip=new GZipStream(stream,CompressionMode.Decompress);
        await foreach(var maybe in JsonSerializer.DeserializeAsyncEnumerable<Receipt>(zip))
        {
            var r=maybe??throw new InvalidDataException("M15_NULL_RECEIPT");
            Need(hours.ContainsKey(r.Symbol)&&r.H is 1 or 2&&
                Enum.TryParse<NativePriceComponent>(r.Target,out var target)&&target!=NativePriceComponent.ObservedBarExtremaOrder&&
                r.Adaptive.At==r.At&&r.Adaptive.LatestTrainingAt<r.At&&r.LatestFeedbackAt<r.At&&
                r.At%Hour==Offset,"M15_FROZEN_FORECAST_IDENTITY");
            // Enum.TryParse above is guarded by Need; parse explicitly for definite assignment.
            target=Enum.Parse<NativePriceComponent>(r.Target);
            var key=(r.Symbol,r.H,r.Target);
            if(!groups.TryGetValue(key,out var g))groups.Add(key,g=new());
            g.Advance(r.At);
            long origin=r.At-Offset;
            var state=panel.State(r.Symbol,origin,r.At);
            Need(state is not null&&hours[r.Symbol].ContainsKey(origin)&&origin+r.H*Hour<=h1.Until,"M15_FROZEN_ORIGIN_IDENTITY");
            decimal? shape=NativeM15ResidualFeature.Read(hours[r.Symbol][origin],state!.Scale,r.At,quarters[r.Symbol]);
            if(!shape.HasValue)continue;
            g.ShapeSupported++;
            var label=panel.Label(state!,r.H,origin+r.H*Hour);
            if(label.Value(target) is not decimal actual)continue;
            g.Known++;
            decimal baseline=r.Adaptive.Mean;
            if(g.Fit is { } fit)
            {
                Need(fit.LatestAvailableAt<g.DayCutoff&&g.DayCutoff<=r.At,"M15_FIT_CAUSALITY");
                decimal bias=Bound(baseline+fit.Bias,target),augmented=Bound(baseline+fit.Correction(shape.Value),target);
                g.Common++;
                if(Math.Sign(augmented)!=Math.Sign(baseline))g.NewSign++;
                foreach(var (method,pred) in new[]{("FROZEN_ADAPTIVE_H1",baseline),("BIAS_ONLY",bias),("M15_INCREMENTAL",augmented)})
                {
                    var k=(r.Symbol,r.H,r.Target,r.At/Day,method);
                    if(!scores.TryGetValue(k,out var tally))scores.Add(k,tally=new());
                    tally.Add(pred,actual,baseline);
                }
            }
            // Observation is released only after its own target maturity and
            // after the current prediction, and used from a later complete day.
            g.Pending.Enqueue(new(origin,label.AvailableAt,shape.Value,actual-baseline));
        }
        var daily=scores.Select(x=>new{x.Key.Symbol,x.Key.H,x.Key.Target,x.Key.Day,x.Key.Method,x.Value.N,
            Mse=x.Value.Squared/x.Value.N,Mae=x.Value.Absolute/x.Value.N,SignedNormalizedPrice=x.Value.Signed/x.Value.N,
            x.Value.SignChanges}).ToArray();
        foreach(var g in daily.GroupBy(x=>(x.Symbol,x.H,x.Target,x.Day)))
            Need(g.Count()==3&&g.Select(x=>x.N).Distinct().Count()==1,"M15_MATCHED_SUPPORT");
        var overall=daily.GroupBy(x=>(x.H,x.Target,x.Method)).Select(g=>new{g.Key.H,g.Key.Target,g.Key.Method,
            Observations=g.Sum(x=>x.N),Days=g.Select(x=>x.Day).Distinct().Count(),ChangedSigns=g.Sum(x=>x.SignChanges),
            DaySymbolBalancedMse=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Mse)),
            DaySymbolBalancedMae=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Mae)),
            DaySymbolBalancedSignedNormalizedPrice=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.SignedNormalizedPrice))}).ToArray();
        Need(groups.Count==13*2*3&&overall.Length==18&&overall.All(x=>x.Observations>0),"M15_NONEMPTY_MATCHED_EVALUATION");
        Directory.CreateDirectory(args[3]);
        var summary=new{Study,H1Bars=78605,M15Bars=313593,Symbols=13,Overall=overall,
            Coverage=groups.Select(x=>new{x.Key.Symbol,x.Key.H,x.Key.Target,x.Value.Receipts,x.Value.ShapeSupported,x.Value.Known,x.Value.Common,x.Value.NewSign}),
            OriginalForecastsRefitted=0,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            PortfolioEvaluated=false,IndependentConfirmation=false,NormalizedPriceNotMonetary=true,
            EndpointSignOnlyNotTrade=true,SameSupport=true,OriginalH1OutcomesReconstructedForScoring=true};
        File.WriteAllBytes(Path.Combine(args[3],"summary.json"),JsonSerializer.SerializeToUtf8Bytes(summary));
        foreach(var x in overall)Console.WriteLine("M15_INCREMENTAL_RESULT "+JsonSerializer.Serialize(x));
        return 0;
    }
}
