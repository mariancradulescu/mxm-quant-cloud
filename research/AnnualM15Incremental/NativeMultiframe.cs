using System.Text.Json;
using Mxm.Core;
internal static partial class AnnualM15Incremental
{
    const string NativeStudy="OWNER_ANNUAL_NATIVE_COMPLEMENTARY_CONSUMPTION_1";
    sealed class NativeScore
    {
        public int N;
        public decimal Mse,Mae,Signed;
        public void Add(decimal pred,decimal actual){N++;decimal e=pred-actual;Mse+=e*e;Mae+=Math.Abs(e);Signed+=Math.Sign(pred)*actual;}
    }
    static int NativeMultiframe(string h1Path,string m15Path,string output)
    {
        var h1=Read(h1Path);var m15=Read(m15Path);
        Need(h1.Study=="OWNER_ANNUAL_H1_ADAPTIVE_PREDICTION_1"&&m15.Study==Study&&h1.SourceSha256==H1Sha&&m15.SourceSha256==M15Sha&&
            h1.From==1727740800000L&&h1.Until==1759276800000L&&h1.From==m15.From&&h1.Until==m15.Until&&
            h1.Series.Length==13&&m15.Series.Length==13&&h1.Series.Sum(s=>s.Bars.Length)==78605&&m15.Series.Sum(s=>s.Bars.Length)==313593&&
            h1.Series.Select(s=>s.Symbol).Order().SequenceEqual(m15.Series.Select(s=>s.Symbol).Order()),"NATIVE_MULTIFRAME_SOURCE_BINDING");
        const long split=1743465600000L;
        var daily=new Dictionary<(string Phase,string Symbol,long Day,string Method),NativeScore>();
        var coverage=new Dictionary<string,int>();
        void Count(string reason)=>coverage[reason]=coverage.GetValueOrDefault(reason)+1;
        foreach(var h in h1.Series.OrderBy(s=>s.Symbol,StringComparer.Ordinal))
        {
            var q=m15.Series.Single(s=>s.Symbol==h.Symbol);
            NativeTimeframeSourceSeries Prefix(NativeSourceSeries s,NativeBarTimeframe tf,long at)=>new(s.Symbol,tf,
                NativeClosedInformationalHistory.ReadWitnessed(at,s.Bars.Length,i=>s.Bars[i].OpenAt,i=>s.Bars[i],NativeComplementaryTimeframes.HistoryBars(tf)));
            for(int i=0;i+2<h.Bars.Length;i++)
            {
                var anchor=h.Bars[i];long at=anchor.CloseAt+Offset;
                Count("Origins");
                // Freeze predictors before reading the outcome. Historical
                // successor clock is a proxy; no online publication guarantee.
                if(h.Bars[i+1].OpenAt!=anchor.CloseAt||anchor.High<=anchor.Low){Count("MissingAdjacentAnchor");continue;}
                var model=NativeComplementaryTimeframes.Predict(new[]{Prefix(h,NativeBarTimeframe.H1,at),Prefix(q,NativeBarTimeframe.M15,at)},at).SingleOrDefault();
                if(model is null||model.OriginAt!=anchor.CloseAt||model.AnchorPrice!=anchor.Close||
                    model.M15OnlyFit is not { } fixedM15){Count("MissingCommonM15Support");continue;}
                Need(model.Through<at&&model.BaselineFit.LatestAvailableAt<at&&fixedM15.LatestAvailableAt<at&&
                    model.BaselineFit.Samples==fixedM15.Samples&&fixedM15.Samples==model.Samples,"NATIVE_MULTIFRAME_COMMON_CAUSAL_SUPPORT");
                var label=h.Bars[i+1];long available=h.Bars[i+2].OpenAt;
                if(label.CloseAt!=available||label.OpenAt!=anchor.CloseAt||available>=h1.Until||at<split&&available>=split)
                {Count("CensoredOrCrossPhase");continue;}
                string phase=at<split?"EARLIER_EXPOSED":"LATER_EXPOSED";
                decimal y=(label.Close-anchor.Close)/(anchor.High-anchor.Low);
                foreach(var (method,pred) in new[]{("ZERO",0m),("COMMON_H1",model.BaselineFit.Mean),("FIXED_M15",fixedM15.Mean),("ADAPTIVE_NATIVE",model.Fit.Mean)})
                {
                    var key=(phase,h.Symbol,at/Day,method);
                    if(!daily.TryGetValue(key,out var s))daily.Add(key,s=new());
                    s.Add(pred,y);
                }
                Count("Common");if(model.SelectedMask!=0)Count("AdaptiveSelectedM15");
            }
        }
        foreach(var d in daily.GroupBy(x=>(x.Key.Phase,x.Key.Symbol,x.Key.Day)))
            Need(d.Count()==4&&d.Select(x=>x.Value.N).Distinct().Count()==1,"NATIVE_MULTIFRAME_IDENTICAL_SCORE_POPULATION");
        var overall=daily.GroupBy(x=>(x.Key.Phase,x.Key.Method)).Select(g=>new{g.Key.Phase,g.Key.Method,
            Observations=g.Sum(x=>x.Value.N),Days=g.Select(x=>x.Key.Day).Distinct().Count(),
            Mse=g.GroupBy(x=>x.Key.Day).Average(d=>d.Average(x=>x.Value.Mse/x.Value.N)),
            Mae=g.GroupBy(x=>x.Key.Day).Average(d=>d.Average(x=>x.Value.Mae/x.Value.N)),
            SignedNormalizedEndpoint=g.GroupBy(x=>x.Key.Day).Average(d=>d.Average(x=>x.Value.Signed/x.Value.N))}).ToArray();
        Need(overall.Length==8&&overall.All(x=>x.Observations>0),"NATIVE_MULTIFRAME_NONEMPTY");
        var result=new{Study=NativeStudy,H1Bars=78605,M15Bars=313593,Symbols=13,Overall=overall,Coverage=coverage,
            SameSupport=true,SuccessorClockHistoricalProxy=true,NormalizedPriceNotMonetary=true,OriginalForecastsRefitted=0,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,PortfolioEvaluated=false,IndependentConfirmation=false};
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(result));
        foreach(var row in overall)Console.WriteLine("NATIVE_MULTIFRAME_RESULT "+JsonSerializer.Serialize(row));
        return 0;
    }
}
