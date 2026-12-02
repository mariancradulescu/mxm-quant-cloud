using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

internal static class EtfNativeContext
{
    const long Day=86400000L;
    const string Study="OWNER_ETF_NATIVE_CONTEXT_RECONCILIATION_1";
    record Series(string Symbol,string Timeframe,NativeClosedMarketBar[] Bars);
    record Input(string Study,long From,long End,Series[] Series);
    record Label(long At,long Mature,int Local,int? Qqq,int? Spy,decimal Move);
    static int Sign(NativeClosedMarketBar b)=>Math.Sign(b.Close-b.Open);
    static string? Key(Label row,int mode)=>mode switch
    {
        0=>row.Local.ToString(),1=>row.Qqq is int q?$"{row.Local}/{q}":null,
        2=>row.Spy is int s?$"{row.Local}/{s}":null,
        _=>row.Qqq is int q&&row.Spy is int s?$"{row.Local}/{q}/{s}":null
    };
    static (decimal Mean,decimal Sem,int Days,int N)? Fit(IEnumerable<Label> rows,long cutoff,int mode,string key)
    {
        var eligible=rows.Where(x=>x.Mature<cutoff&&Key(x,mode)==key).ToArray();
        var days=eligible.GroupBy(x=>x.Mature/Day).Select(g=>g.Average(x=>x.Move)).ToArray();
        if(eligible.Length<12||days.Length<3)return null;
        decimal mean=days.Average();
        decimal sem=(decimal)Math.Sqrt((double)(days.Sum(v=>(v-mean)*(v-mean))/(days.Length*(days.Length-1m))));
        return (mean,sem,days.Length,eligible.Length);
    }
    public static int SelfTest()
    {
        var rows=Enumerable.Range(1,3).SelectMany(d=>Enumerable.Range(0,4).Select(i=>new Label(d*Day-1,d*Day,1,1,-1,-1m))).ToArray();
        var future=rows.Select(x=>x with {Mature=4*Day,Move=1000m});
        var f=Fit(rows.Concat(future),4*Day,3,"1/1/-1");
        if(f is not {Mean:-1m,Days:3,N:12}||Fit(rows,3*Day,3,"1/1/-1") is not null||
            Key(rows[0] with {Qqq=null},3) is not null)throw new InvalidDataException("ETF_CONTEXT_STRICT_MATURITY");
        Console.WriteLine("ETF_CONTEXT_STRICT_MATURITY passed; synthetic, no economic qualification");return 0;
    }
    public static int Run(string path,string output)
    {
        var bytes=File.ReadAllBytes(path);
        var options=new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString};
        var input=JsonSerializer.Deserialize<Input>(bytes,options)!;
        var expected=new[]{"QQQ.US","SPY.US","US500","NAS100","US2000"};
        if(input.Study!=Study||input.End<=input.From||input.Series.Length!=10||
            !input.Series.Select(s=>(s.Symbol,s.Timeframe)).ToHashSet().SetEquals(expected.SelectMany(s=>new[]{"H1","M15"}.Select(tf=>(s,tf)))))
            throw new InvalidDataException("ETF_CONTEXT_REGISTERED_SCOPE");
        foreach(var s in input.Series)
        {
            long width=s.Timeframe=="H1"?3600000L:900000L;
            if(s.Bars.Any(b=>b.CloseAt-b.OpenAt!=width||b.OpenAt< input.From||b.CloseAt>input.End||b.Low<=0m||
                b.Low>Math.Min(b.Open,b.Close)||b.High<Math.Max(b.Open,b.Close)||b.TickVolume<0)||
                s.Bars.Zip(s.Bars.Skip(1),(a,b)=>a.CloseAt<=b.OpenAt).Any(x=>!x))
                throw new InvalidDataException("ETF_CONTEXT_CLOCK_OR_PRICE");
        }
        var results=new List<object>();
        foreach(var tf in new[]{"H1","M15"})foreach(var symbol in expected.Skip(2))
        {
            var local=input.Series.Single(s=>s.Symbol==symbol&&s.Timeframe==tf).Bars;
            var q=input.Series.Single(s=>s.Symbol=="QQQ.US"&&s.Timeframe==tf).Bars.ToDictionary(b=>b.CloseAt);
            var s=input.Series.Single(s=>s.Symbol=="SPY.US"&&s.Timeframe==tf).Bars.ToDictionary(b=>b.CloseAt);
            var labels=new List<Label>();
            for(int i=1;i<local.Length-1;i++)
            {
                var b=local[i];var next=local[i+1];
                if(local[i-1].CloseAt!=b.OpenAt||b.CloseAt!=next.OpenAt)continue;
                decimal range=Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-local[i-1].Close),Math.Abs(b.Low-local[i-1].Close)));
                if(range<=0m)continue;
                labels.Add(new(b.CloseAt+1,next.CloseAt,Sign(b),q.TryGetValue(b.CloseAt,out var qb)?Sign(qb):null,
                    s.TryGetValue(b.CloseAt,out var sb)?Sign(sb):null,(next.Close-b.Close)/range));
            }
            var models=new[]{"LOCAL","LOCAL_QQQ_LAG","LOCAL_SPY_LAG","LOCAL_QQQ_SPY_LAG"};
            var cached=new Dictionary<(long,int,string),(decimal Mean,decimal Sem,int Days,int N)?>();
            (decimal Mean,decimal Sem,int Days,int N)? Forecast(Label row,int mode)
            {
                if(Key(row,mode) is not string key)return null;
                long cutoff=row.At/Day*Day;
                var k=(cutoff,mode,key);
                if(!cached.TryGetValue(k,out var value))cached.Add(k,value=Fit(labels,cutoff,mode,key));
                return value;
            }
            for(int mode=0;mode<4;mode++)
            {
                int n=0,hit=0,matched=0;decimal error=0m,signed=0m,localError=0m,newError=0m,uncertainty=0m;
                foreach(var row in labels)
                {
                    if(Forecast(row,mode) is not { } f)continue;
                    n++;error+=Math.Abs(f.Mean-row.Move);signed+=Math.Sign(f.Mean)*row.Move;uncertainty+=f.Sem;
                    if(Math.Sign(f.Mean)*row.Move>0m)hit++;
                    if(Forecast(row,0) is { } baseline)
                    {matched++;localError+=Math.Abs(baseline.Mean-row.Move);newError+=Math.Abs(f.Mean-row.Move);}
                }
                results.Add(new {Symbol=symbol,Timeframe=tf,Model=models[mode],Eligible=labels.Count,Scored=n,
                    MeanAbsoluteError=n>0?(decimal?)(error/n):null,MeanSignedObservedMove=n>0?(decimal?)(signed/n):null,
                    DirectionHits=hit,MeanDayBlockSem=n>0?(decimal?)(uncertainty/n):null,MatchedWithLocal=matched,
                    MatchedLocalMae=matched>0?(decimal?)(localError/matched):null,MatchedNewMae=matched>0?(decimal?)(newError/matched):null});
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new {Study,InputSha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            input.From,input.End,Results=results,PriceInformationOnly=true,PortfolioEvaluated=false,HistoricalCostsCertified=false,
            Selection=false,FixedDiagnosticComparisons=24,IndependentConfirmationCertified=false,Orders=0,CloudActivated=false}));return 0;
    }
}
