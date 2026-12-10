using System.Text.Json;
using Mxm.Core;

internal static class PeerStateStudy
{
    const long Day=86400000L,Hour=3600000L,Offset=15000L;
    const string Study="OWNER_ANNUAL_H1_PEER_STATE_1";
    record Forecast(decimal Mean,decimal Probability);
    sealed class Bucket
    {
        public int Rows,Days;
        public long Latest;
        long day=-1;int n;decimal sum,pos,finishedMean,finishedProb;
        public void Add(long at,decimal y)
        {
            long d=at/Day;
            if(d<day||at<Latest)throw new InvalidDataException("PEER_MATURITY_ORDER");
            if(d!=day)
            {
                if(n>0){finishedMean+=sum/n;finishedProb+=pos/n;}
                day=d;n=0;sum=pos=0;Days++;
            }
            n++;Rows++;sum+=y;pos+=y>0m?1m:0m;Latest=at;
        }
        public Forecast? Fit(long cutoff)
        {
            if(Rows<24||Days<5)return null;
            if(Latest>=cutoff)throw new InvalidDataException("PEER_FUTURE_LABEL");
            return new((finishedMean+sum/n)/Days,(finishedProb+pos/n)/Days);
        }
    }
    sealed class Score
    {
        public int N;public decimal Squared,Absolute,Brier,Signed;
        public void Add(Forecast f,decimal y)
        {
            N++;decimal e=f.Mean-y;Squared+=e*e;Absolute+=Math.Abs(e);
            e=f.Probability-(y>0m?1m:0m);Brier+=e*e;Signed+=Math.Sign(f.Mean)*y;
        }
    }
    static void Check(bool ok,string name){if(!ok)throw new InvalidDataException(name);}
    static Forecast Shrink(Forecast local,Forecast conditional,int days)
    {decimal w=days/(days+5m);return new(local.Mean+w*(conditional.Mean-local.Mean),local.Probability+w*(conditional.Probability-local.Probability));}
    static Forecast Average(List<Forecast> f)=>new(f.Average(x=>x.Mean),f.Average(x=>x.Probability));
    public static void SelfTest()
    {
        var b=new Bucket();for(int d=1;d<=5;d++)for(int i=0;i<5;i++)b.Add(d*Day+i,d);
        var fit=b.Fit(6*Day)!;Check(fit.Mean==3m&&fit.Probability==1m,"PEER_DAY_BALANCE");
        b.Add(5*Day+5,11);Check(b.Fit(6*Day)!.Mean==3.2m,"PEER_WITHIN_DAY_WEIGHT");
        bool refused=false;try{b.Fit(5*Day+5);}catch(InvalidDataException){refused=true;}Check(refused,"PEER_STRICT_CLOCK");
        Check(Shrink(new(0,.4m),new(2,.8m),5)==new Forecast(1,.6m),"PEER_SHRINK");
        Console.WriteLine("PEER_STATE_LITERAL_PASS");
    }
    public static int Run(NativeSourceSeries[] series,long from,long until,string source,string output)
    {
        var panel=new NativePartialPricePanel(series);
        var states=series.ToDictionary(s=>s.Symbol,s=>s.Bars.Select(b=>panel.State(s.Symbol,b.CloseAt,b.CloseAt+Offset))
            .OfType<NativePartialPriceState>().ToArray());
        var signs=states.ToDictionary(x=>x.Key,x=>x.Value.ToDictionary(s=>s.Origin,s=>Math.Sign(s.Features[0]!.Value)));
        var daily=new Dictionary<(string Symbol,int H,string Target,string Model,long Day),Score>();
        var census=new List<object>();
        foreach(var symbol in states.Keys.OrderBy(x=>x,StringComparer.Ordinal))
        foreach(int h in new[]{1,2})
        {
            var peers=states.Keys.Where(x=>x!=symbol).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            var rows=states[symbol].Where(s=>s.Origin+h*Hour<=until).Select(s=>new NativePartialPriceRow(s,panel.Label(s,h,s.Origin+h*Hour))).ToArray();
            foreach(var target in new[]{NativePriceComponent.Endpoint,NativePriceComponent.Favorable,NativePriceComponent.Adverse})
            {
                var local=new Dictionary<(string Peer,int Own),Bucket>();
                var conditional=new Dictionary<(string Peer,int Own,int PeerSign),Bucket>();
                int k=0,requested=0,supported=0,known=0,scored=0;long lastCutoff=-1;int totalPeers=0;
                foreach(var row in rows)
                {
                    long at=row.State.Origin+Offset,cutoff=at/Day*Day;
                    int own=signs[symbol][row.State.Origin];requested++;
                    if(cutoff!=lastCutoff)
                    {
                        lastCutoff=cutoff;
                        while(k<rows.Length&&rows[k].Label.AvailableAt<cutoff)
                        {
                            var past=rows[k++];if(past.Label.Value(target) is not decimal y)continue;
                            int o=signs[symbol][past.State.Origin];
                            foreach(var peer in peers)
                            {
                                if(!signs[peer].TryGetValue(past.State.Origin,out int q))continue;
                                if(!local.TryGetValue((peer,o),out var l))local.Add((peer,o),l=new());
                                if(!conditional.TryGetValue((peer,o,q),out var c))conditional.Add((peer,o,q),c=new());
                                l.Add(past.Label.AvailableAt,y);c.Add(past.Label.AvailableAt,y);
                            }
                        }
                    }
                    var locals=new List<Forecast>();var relations=new List<Forecast>();
                    foreach(var peer in peers)
                    {
                        if(!signs[peer].TryGetValue(row.State.Origin,out int q)||
                            !local.TryGetValue((peer,own),out var l)||!conditional.TryGetValue((peer,own,q),out var c))continue;
                        var lf=l.Fit(cutoff);var cf=c.Fit(cutoff);
                        if(lf is null||cf is null)continue;
                        locals.Add(lf);relations.Add(Shrink(lf,cf,c.Days));
                    }
                    // Select supported forecasts before reading the current outcome.
                    if(locals.Count>=2)
                    {
                        supported++;totalPeers+=locals.Count;
                        var lf=Average(locals);var rf=Average(relations);
                        if(row.Label.Value(target) is decimal y)
                        {
                            scored++;
                            foreach(var f in new[]{("MATCHED_LOCAL",lf),("PAIR_CONDITIONAL",rf)})
                            {
                                var key=(symbol,h,target.ToString(),f.Item1,at/Day);
                                if(!daily.TryGetValue(key,out var s))daily.Add(key,s=new());
                                s.Add(f.Item2,y);
                            }
                        }
                    }
                    if(row.Label.Value(target).HasValue)known++;
                }
                census.Add(new{Symbol=symbol,H=h,Target=target.ToString(),Requested=requested,KnownLabels=known,CommonForecasts=supported,CommonScored=scored,
                    MeanSupportedPeers=supported>0?(decimal)totalPeers/supported:0m});
            }
        }
        var result=daily.Select(x=>new{x.Key.Symbol,x.Key.H,x.Key.Target,x.Key.Model,x.Key.Day,x.Value.N,Mse=x.Value.Squared/x.Value.N,
            Mae=x.Value.Absolute/x.Value.N,Brier=x.Value.Brier/x.Value.N,SignedNormalizedPrice=x.Value.Signed/x.Value.N}).ToArray();
        foreach(var g in result.GroupBy(x=>(x.Symbol,x.H,x.Target,x.Day)))
            Check(g.Count()==2&&g.Select(x=>x.N).Distinct().Count()==1,"PEER_MATCHED_SCORING");
        var overall=result.GroupBy(x=>(x.H,x.Target,x.Model)).Select(g=>new{g.Key.H,g.Key.Target,g.Key.Model,Days=g.Select(x=>x.Day).Distinct().Count(),
            Observations=g.Sum(x=>x.N),DaySymbolBalancedMse=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Mse)),
            DaySymbolBalancedMae=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Mae)),
            DaySymbolBalancedBrier=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.Brier)),
            DaySymbolBalancedSignedNormalizedPrice=g.GroupBy(x=>x.Day).Average(d=>d.Average(x=>x.SignedNormalizedPrice))}).ToArray();
        Check(overall.Length==12&&overall.All(x=>x.Observations>0),"PEER_NONEMPTY");
        Directory.CreateDirectory(output);
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study,SourceSha256=source,
            InputBars=series.Sum(x=>x.Bars.Length),InputSymbols=series.Length,From=from,Until=until,Overall=overall,Coverage=census,
            SameSupport=true,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,PortfolioEvaluated=false,
            IndependentConfirmation=false,CloudActivated=false,PeerAssetClassNotAssumed=true,Normalization="LOCAL_TRUE_RANGE_NOT_EUR_OR_R",
            Fit="STRICTLY_PRIOR_COMPLETED_MATURITY_DAYS",PeerIndependenceAssumed=false}));
        File.WriteAllBytes(Path.Combine(output,"daily.json"),JsonSerializer.SerializeToUtf8Bytes(result));
        return 0;
    }
}
