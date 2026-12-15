using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;
internal static class RecoveredTransitionEstate
{
    const long Day=86400000L;
    static readonly int[] Horizons={1,3};
    static readonly long Selection=new DateTimeOffset(2026,5,1,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    static readonly long Evaluation=new DateTimeOffset(2026,8,1,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    static string Phase(long at)=>at<Selection?"DEVELOPMENT":at<Evaluation?"SELECTION":"EXPOSED";
    record Item(string Symbol,string Timeframe,string File,string Sha256,int Rows);
    record Series(string Symbol,string Timeframe,NativeClosedMarketBar[] Bars);
    record Label(long At,long Mature,int Horizon,int Direction,int Run,int[] FixedSignals,decimal Move,decimal Up,decimal Down);
    sealed class Stat
    {
        public long N,Active,Hits;public decimal Move,Favorable,Adverse;
        public void Add(Label l,int side){N++;if(side==0)return;Active++;if(side*l.Move>0)Hits++;
            Move+=side*l.Move;Favorable+=side>0?l.Up:l.Down;Adverse+=side>0?l.Down:l.Up;}
    }
    static int Hrc(NativeClosedMarketBar[] bars,int i,int n)
    {
        if(i<n+1)return 0;Span<decimal> r=stackalloc decimal[n+1];
        for(int j=0;j<=n;j++){int k=i-n+j;if(bars[k-1].CloseAt!=bars[k].OpenAt)return 0;r[j]=bars[k].Close-bars[k-1].Close;}
        decimal x=0,y=0;for(int j=0;j<n;j++){x+=r[j];y+=r[j+1];}x/=n;y/=n;
        decimal xy=0,xx=0,yy=0;for(int j=0;j<n;j++){decimal a=r[j]-x,b=r[j+1]-y;xy+=a*b;xx+=a*a;yy+=b*b;}
        if(xx==0||yy==0)return 0;
        double corr=(double)xy/(Math.Sqrt((double)xx)*Math.Sqrt((double)yy));
        return Math.Abs(corr)<.2?0:Math.Sign(corr)*Math.Sign(r[^1]);
    }
    static bool Contiguous(NativeClosedMarketBar[] bars,int first,int last)
    {
        for(int j=first;j<=last;j++)if(bars[j-1].CloseAt!=bars[j].OpenAt)return false;
        return true;
    }
    // Predictive comparison only. Future bars are used exclusively for scoring
    // matured labels, never for selecting a state or creating a forecast.
    sealed class PersistenceScore
    {
        public long Eligible,Supported,Censored,Scored,Active,DirectionHits,PositiveSigned,NegativeSigned;
        public decimal AbsoluteError,SquaredError,SignedMove,FavorableObserved,AdverseObserved;
        public void Add((decimal Mean,decimal Sem,int Count,int Days)? f,decimal? move,decimal up,decimal down)
        {
            Eligible++;
            if(f is not { } v)return;
            Supported++;
            if(move is not decimal actual){Censored++;return;}
            Scored++;decimal error=v.Mean-actual;AbsoluteError+=Math.Abs(error);SquaredError+=error*error;
            int side=Math.Abs(v.Mean)>v.Sem?Math.Sign(v.Mean):0;
            if(side==0)return;
            Active++;decimal signed=side*actual;SignedMove+=signed;
            if(signed>0){DirectionHits++;PositiveSigned++;}else if(signed<0)NegativeSigned++;
            FavorableObserved+=side>0?up:down;AdverseObserved+=side>0?down:up;
        }
        public object Report()=>new {Eligible,Supported,Censored,Scored,Active,DirectionHits,PositiveSigned,NegativeSigned,
            MeanAbsoluteError=Scored==0?(decimal?)null:AbsoluteError/Scored,
            MeanSquaredError=Scored==0?(decimal?)null:SquaredError/Scored,
            MeanSignedCloseMove=Scored==0?(decimal?)null:SignedMove/Scored,
            ActiveDirectionHitFraction=Active==0?(decimal?)null:(decimal)DirectionHits/Active,
            MeanRetrospectiveFavorable=Active==0?(decimal?)null:FavorableObserved/Active,
            MeanRetrospectiveAdverse=Active==0?(decimal?)null:AdverseObserved/Active};
    }
    static decimal PersistenceRange(NativeClosedMarketBar b,decimal previous)=>
        Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-previous),Math.Abs(b.Low-previous)));
    static (decimal Mean,decimal Sem,int Count,int Days)? PersistenceEstimate(List<(decimal Move,long Day)> rows)
    {
        if(rows.Count<3)return null;
        var days=rows.GroupBy(x=>x.Day).Select(g=>g.Average(x=>x.Move)).ToArray();
        if(days.Length<2)return null;
        decimal mean=days.Average();
        decimal sem=(decimal)Math.Sqrt(rows.Sum(x=>Math.Pow((double)(x.Move-mean),2))/(rows.Count*(rows.Count-1d)));
        decimal cluster=(decimal)Math.Sqrt(days.Sum(x=>Math.Pow((double)(x-mean),2))/(days.Length*(days.Length-1d)));
        return (mean,Math.Max(sem,cluster),rows.Count,days.Length);
    }
    // Prequential estimation of the marginal value of the second state.
    // Equal weight per mature day; no independence assumption on forecasts.
    sealed class BlendMemory
    {
        readonly Queue<(long At,decimal Cross,decimal Square)> pending=new();
        readonly SortedDictionary<long,(decimal Cross,decimal Square,int N)> daily=new();
        public void Observe(long maturity,decimal first,decimal second,decimal actual)
        {
            decimal d=second-first;
            pending.Enqueue((maturity,d*(actual-first),d*d));
        }
        public decimal Weight(long at)
        {
            while(pending.TryPeek(out var x)&&x.At<at)
            {
                pending.Dequeue();long day=x.At/Day;
                var d=daily.GetValueOrDefault(day);
                daily[day]=(d.Cross+x.Cross,d.Square+x.Square,d.N+1);
            }
            foreach(long d in daily.Keys.TakeWhile(d=>d<at/Day-30).ToArray())daily.Remove(d);
            if(daily.Count<3)return 0m;
            decimal numerator=daily.Values.Sum(d=>d.Cross/d.N),denominator=daily.Values.Sum(d=>d.Square/d.N);
            if(denominator<=0m)return 0m;
            return Math.Clamp(numerator/denominator,0m,1m)*daily.Count/(daily.Count+4m);
        }
    }
    static (decimal Mean,decimal Sem,int Count,int Days)? Blend(
        (decimal Mean,decimal Sem,int Count,int Days)? first,
        (decimal Mean,decimal Sem,int Count,int Days)? second,decimal w)
    {
        if(first is not { } a||second is not { } b||w<=0m)return first;
        if(w>1m)throw new ArgumentException("PERSISTENCE_BLEND_WEIGHT");
        decimal mean=(1m-w)*a.Mean+w*b.Mean;
        // The extra state is nested inside the first; errors are correlated.
        // Never shrink uncertainty just because two related estimates exist.
        decimal sem=Math.Max(a.Sem,(1m-w)*a.Sem+w*b.Sem+w*(1m-w)*Math.Abs(a.Mean-b.Mean));
        return (mean,sem,a.Count,a.Days);
    }
    public static int PersistenceBlendSelfTest()
    {
        var a=(Mean:1m,Sem:.2m,Count:12,Days:4);
        var b=(Mean:2m,Sem:.1m,Count:6,Days:3);
        if(Blend(a,b,0m)!=a||Blend(a,b,.5m) is not {Mean:1.5m,Sem:>=.2m}||Blend(a,null,.5m)!=a)
            throw new InvalidDataException("PERSISTENCE_BLEND_PARITY");
        var m=new BlendMemory();
        for(int i=1;i<=3;i++)m.Observe(i*Day,1m,2m,2m);
        if(m.Weight(3*Day)!=0m||m.Weight(3*Day+1)!=3m/7m||m.Weight(40*Day)!=0m)
            throw new InvalidDataException("PERSISTENCE_BLEND_MATURITY");
        var adverse=new BlendMemory();
        for(int i=1;i<=3;i++)adverse.Observe(i*Day,1m,2m,0m);
        if(adverse.Weight(4*Day)!=0m)throw new InvalidDataException("PERSISTENCE_BLEND_ADVERSE");
        return 0;
    }
    public static int RunPersistence(string folder,string output,bool incremental=false,long? recentFrom=null,long? recentUntil=null)
    {
        var options=new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString};
        string manifestPath=Path.Combine(folder,"manifest.json");
        var manifest=JsonSerializer.Deserialize<Item[]>(File.ReadAllBytes(manifestPath),options)!;
        bool recent=recentFrom.HasValue&&recentUntil.HasValue;
        if(recentFrom.HasValue!=recentUntil.HasValue||recent&&(!incremental||recentFrom!.Value>=recentUntil!.Value))
            throw new InvalidDataException("PERSISTENCE_RECENT_WINDOW");
        if((recent?manifest.Length<701:incremental?manifest.Length is <701 or >707:manifest.Length!=701)||manifest.Select(x=>x.Symbol).Distinct().Count()!=111||
            manifest.Select(x=>(x.Symbol,x.Timeframe)).Distinct().Count()!=manifest.Length)
            throw new InvalidDataException("PERSISTENCE_ESTATE_MANIFEST");
        var results=new List<object>();long labels=0;int series=0;
        foreach(var item in manifest.Where(x=>x.Timeframe is "M15" or "H1"))
        {
            if(Path.GetFileName(item.File)!=item.File)throw new InvalidDataException("PERSISTENCE_ESTATE_PATH");
            string path=Path.Combine(folder,item.File);
            using(var stream=File.OpenRead(path))
                if(Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()!=item.Sha256)
                    throw new InvalidDataException("PERSISTENCE_ESTATE_HASH");
            var data=JsonSerializer.Deserialize<Series>(File.ReadAllBytes(path),options)!;
            var bars=data.Bars;long width=(long)Enum.Parse<NativeBarTimeframe>(item.Timeframe)*60000;
            if(data.Symbol!=item.Symbol||data.Timeframe!=item.Timeframe||bars.Length!=item.Rows||
                bars.Any(b=>b.CloseAt-b.OpenAt!=width||b.Low<=0||b.Low>Math.Min(b.Open,b.Close)||b.High<Math.Max(b.Open,b.Close))||
                bars.Zip(bars.Skip(1)).Any(p=>p.First.CloseAt>p.Second.OpenAt))
                throw new InvalidDataException("PERSISTENCE_ESTATE_SERIES");
            var strata=new Dictionary<(string Phase,int Window,string Model),PersistenceScore>();
            var memories=new[]{new BlendMemory(),new BlendMemory()};
            var usage=new Dictionary<(string Phase,int Window,string Model),(long Count,long Active,decimal Weight)>();
            void WeightReceipt(string phase,int window,string model,decimal weight)
            {
                var key=(phase,window,model);var old=usage.GetValueOrDefault(key);
                usage[key]=(old.Count+1,old.Active+(weight>0m?1:0),old.Weight+weight);
            }
            PersistenceScore Score(string phase,int window,string model)
            {
                var key=(phase,window,model);
                if(!strata.TryGetValue(key,out var v))strata.Add(key,v=new());
                return v;
            }
            int[] directions=new int[bars.Length];decimal[] ranges=new decimal[bars.Length];
            bool[] contiguous=new bool[bars.Length];
            for(int i=1;i<bars.Length;i++)
            {
                contiguous[i]=bars[i-1].CloseAt==bars[i].OpenAt;
                if(!contiguous[i])continue;
                directions[i]=Math.Sign(bars[i].Close-bars[i-1].Close);
                ranges[i]=PersistenceRange(bars[i],bars[i-1].Close);
            }
            // Blend state is bounded to 30 mature days; warm only the
            // preceding 31 days, retaining the complete 72-bar prefix for
            // estimates. Never repeat historical score aggregation.
            int firstIndex=2;
            if(recent)
            {
                int warm=Array.FindIndex(bars,b=>b.CloseAt>=recentFrom!.Value-31*Day);
                firstIndex=warm<0?bars.Length:Math.Max(2,warm);
            }
            for(int i=firstIndex;i<bars.Length;i++)
            {
                if(!contiguous[i]||!contiguous[i-1]||ranges[i]<=0m)continue;
                long at=bars[i].CloseAt+1;
                if(recent&&at>=recentUntil!.Value)break;
                bool scoring=!recent||at>=recentFrom!.Value;
                string originalPhase=Phase(at),phase=recent?"RECENT_EXPOSED":originalPhase;
                foreach(int window in new[]{24,72})
                {
                    var single=new List<(decimal Move,long Day)>();var paired=new List<(decimal Move,long Day)>();
                    // j+1 is the matured successor; j+1<=i, so its close is strictly before at.
                    for(int j=Math.Max(2,i-window+1);j<i;j++)
                    {
                        if(!contiguous[j-1]||!contiguous[j]||!contiguous[j+1]||ranges[j]<=0m||
                            directions[j]!=directions[i]||bars[j+1].CloseAt>=at)continue;
                        var row=((bars[j+1].Close-bars[j].Close)/ranges[j],bars[j+1].CloseAt/Day);
                        single.Add(row);if(directions[j-1]==directions[i-1])paired.Add(row);
                    }
                    var first=PersistenceEstimate(single);var second=PersistenceEstimate(paired);
                    var memory=memories[window==24?0:1];
                    decimal fixedWeight=incremental&&first.HasValue&&second.HasValue?(decimal)second.Value.Days/(second.Value.Days+4m):0m;
                    decimal learnedWeight=incremental?memory.Weight(at):0m;
                    if(!first.HasValue||!second.HasValue)learnedWeight=0m;
                    var shrunk=incremental?Blend(first,second,fixedWeight):null;
                    var learned=incremental?Blend(first,second,learnedWeight):null;
                    // The score's availability cannot change the above forecasts or their eligibility.
                    decimal? actual=null;decimal up=0m,down=0m;
                    if(i+1<bars.Length&&contiguous[i+1]&&Phase(bars[i+1].CloseAt+1)==originalPhase&&
                        (!recent||bars[i+1].CloseAt+1<recentUntil!.Value))
                    {
                        actual=(bars[i+1].Close-bars[i].Close)/ranges[i];
                        up=Math.Max(0m,(bars[i+1].High-bars[i].Close)/ranges[i]);
                        down=Math.Max(0m,(bars[i].Close-bars[i+1].Low)/ranges[i]);
                    }
                    if(scoring)
                    {
                        Score(phase,window,"SINGLE").Add(first,actual,up,down);
                        Score(phase,window,"PERSISTENCE").Add(second,actual,up,down);
                        if(first.HasValue&&second.HasValue)
                        {
                            Score(phase,window,"MATCHED_SINGLE").Add(first,actual,up,down);
                            Score(phase,window,"MATCHED_PERSISTENCE").Add(second,actual,up,down);
                        }
                        if(incremental)
                        {
                            Score(phase,window,"SHRINK_FIXED").Add(shrunk,actual,up,down);
                            Score(phase,window,"SHRINK_PREQUENTIAL").Add(learned,actual,up,down);
                            if(first.HasValue)
                            {
                                WeightReceipt(phase,window,"SHRINK_FIXED",fixedWeight);
                                WeightReceipt(phase,window,"SHRINK_PREQUENTIAL",learnedWeight);
                            }
                            if(first.HasValue&&second.HasValue)
                            {
                                Score(phase,window,"MATCHED_SHRINK_FIXED").Add(shrunk,actual,up,down);
                                Score(phase,window,"MATCHED_SHRINK_PREQUENTIAL").Add(learned,actual,up,down);
                            }
                        }
                        if(window==24&&actual.HasValue)labels++;
                    }
                    if(incremental&&first.HasValue&&second.HasValue&&actual is decimal matured)
                        memory.Observe(bars[i+1].CloseAt,first.Value.Mean,second.Value.Mean,matured);
                }
            }
            series++;
            var reports=strata.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Window).ThenBy(x=>x.Key.Model)
                .Select(x=>new {x.Key.Phase,x.Key.Window,x.Key.Model,Metrics=x.Value.Report()}).ToArray();
            if(incremental)results.Add(new {item.Symbol,item.Timeframe,item.Rows,Results=reports,
                BlendUsage=usage.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Window).ThenBy(x=>x.Key.Model).Select(x=>new {x.Key.Phase,x.Key.Window,x.Key.Model,
                    x.Value.Count,x.Value.Active,MeanWeight=x.Value.Weight/x.Value.Count}).ToArray()});
            else results.Add(new {item.Symbol,item.Timeframe,item.Rows,Results=reports});
            Console.WriteLine($"ESTATE_PERSISTENCE_SERIES {item.Symbol} {item.Timeframe} {item.Rows}");
        }
        using var manifestStream=File.OpenRead(manifestPath);
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new {Study=recent?"OWNER_RECENT_ESTATE_CONTEXT_CONSUMPTION_1":incremental?"OWNER_ESTATE_INCREMENTAL_CONTEXT_1":"OWNER_ESTATE_PERSISTENCE_BREADTH_1",
            ManifestSha256=Convert.ToHexString(SHA256.HashData(manifestStream)).ToLowerInvariant(),
            InventoryMarkets=111,EvaluatedSeries=series,EvaluatedMarkets=manifest.Where(x=>x.Timeframe is "M15" or "H1").Select(x=>x.Symbol).Distinct().Count(),
            MaturedLabelClocksAcrossSeries=labels,Windows=new[]{24,72},MinimumSamples=3,MinimumDays=2,
            PriceInformationOnly=true,RetrospectiveExcursionNotExecutable=true,PortfolioEvaluated=false,
            IndependentConfirmationCertified=false,Orders=0,CloudActivated=false,Results=results}));
        return 0;
    }
    public static int Run(string folder,string output)
    {
        var options=new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString};
        var manifest=JsonSerializer.Deserialize<Item[]>(File.ReadAllBytes(Path.Combine(folder,"manifest.json")),options)!;
        var seen=new HashSet<(string,string)>();var results=new List<object>();long total=0;
        string[] methods={"MOMENTUM","HRC1_4","HRC1_8","HRC1_21","SQP1_STATE","RCP1_COMPRESSION"};
        var selection=new Dictionary<(string Tf,int H,string Method,long Day),List<decimal>>();
        foreach(var item in manifest)
        {
            if(!seen.Add((item.Symbol,item.Timeframe))||Path.GetFileName(item.File)!=item.File)throw new InvalidDataException("ESTATE_IDENTITY");
            var path=Path.Combine(folder,item.File);
            using(var stream=File.OpenRead(path))
                if(Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()!=item.Sha256)throw new InvalidDataException("ESTATE_HASH");
            var data=JsonSerializer.Deserialize<Series>(File.ReadAllBytes(path),options)!;
            if(data.Symbol!=item.Symbol||data.Timeframe!=item.Timeframe||data.Bars.Length!=item.Rows)throw new InvalidDataException("ESTATE_SCOPE");
            var bars=data.Bars;long width=(long)Enum.Parse<NativeBarTimeframe>(item.Timeframe)*60000;
            if(bars.Any(b=>b.CloseAt-b.OpenAt!=width||b.Low<=0||b.Low>Math.Min(b.Open,b.Close)||b.High<Math.Max(b.Open,b.Close))||
                bars.Zip(bars.Skip(1)).Any(p=>p.First.CloseAt>p.Second.OpenAt))throw new InvalidDataException("ESTATE_INVALID_BAR");
            var labels=new List<Label>();int run=0,prev=0;
            for(int i=1;i<bars.Length;i++)
            {
                if(bars[i-1].CloseAt!=bars[i].OpenAt){run=0;prev=0;continue;}
                int side=Math.Sign(bars[i].Close-bars[i-1].Close);
                run=side==0?0:side==prev?run+1:1;prev=side;
                if(i<8||!Contiguous(bars,i-7,i))continue;
                decimal atr=0;for(int j=i-7;j<=i;j++)atr+=Math.Max(bars[j].High-bars[j].Low,Math.Max(Math.Abs(bars[j].High-bars[j-1].Close),Math.Abs(bars[j].Low-bars[j-1].Close)));
                atr/=8;if(atr<=0)continue;
                decimal upper=decimal.MinValue,lower=decimal.MaxValue,range=0;
                for(int j=i-8;j<i;j++){upper=Math.Max(upper,bars[j].High);lower=Math.Min(lower,bars[j].Low);range+=bars[j].High-bars[j].Low;}
                int compression=(upper-lower)<=range*.65m?(bars[i].Close>upper?1:bars[i].Close<lower?-1:0):0;
                var signals=new[]{side,Hrc(bars,i,4),Hrc(bars,i,8),Hrc(bars,i,21),0,compression};
                foreach(int h in Horizons)
                {
                    if(i%h!=0||i+h>=bars.Length||!Contiguous(bars,i+1,i+h))continue;
                    long at=bars[i].CloseAt+1,mature=bars[i+h].CloseAt+1;if(Phase(at)!=Phase(mature))continue;
                    decimal up=0,down=0;for(int j=i+1;j<=i+h;j++){up=Math.Max(up,(bars[j].High-bars[i].Close)/atr);down=Math.Max(down,(bars[i].Close-bars[j].Low)/atr);}
                    labels.Add(new(at,mature,h,side,Math.Min(run,4),signals,(bars[i+h].Close-bars[i].Close)/atr,up,down));
                }
            }
            total+=labels.Count;var maturity=labels.OrderBy(l=>l.Mature).ToArray();int k=0;
            var fitted=new Dictionary<(int H,int Side,int Run),List<(long Day,decimal Sum,int N)>>();
            var daily=new Dictionary<(string Phase,int H,string Method,long Day),Stat>();
            foreach(var group in labels.GroupBy(l=>l.At/Day))
            {
                long cutoff=group.Key*Day;
                while(k<maturity.Length&&maturity[k].Mature<cutoff)
                {
                    var l=maturity[k++];if(l.Direction==0)continue;
                    var key=(l.Horizon,l.Direction,l.Run);
                    if(!fitted.TryGetValue(key,out var list))fitted.Add(key,list=new());
                    long d=l.Mature/Day;
                    if(list.Count>0&&list[^1].Day==d){var a=list[^1];list[^1]=(d,a.Sum+l.Move,a.N+1);}
                    else list.Add((d,l.Move,1));
                }
                var forecasts=fitted.ToDictionary(x=>x.Key,x=>{
                    if(x.Value.Count<20)return 0m;
                    return x.Value.Average(a=>a.Sum/a.N);
                });
                foreach(var l in group)
                    for(int i=0;i<methods.Length;i++)
                    {
                        int side=i==4?Math.Sign(forecasts.GetValueOrDefault((l.Horizon,l.Direction,l.Run))):l.FixedSignals[i];
                        var key=(Phase(l.At),l.Horizon,methods[i],group.Key);
                        if(!daily.TryGetValue(key,out var stat))daily.Add(key,stat=new());
                        stat.Add(l,side);
                    }
            }
            foreach(var g in daily.GroupBy(x=>new{x.Key.Phase,x.Key.H,x.Key.Method}))
            {
                results.Add(new{item.Symbol,item.Timeframe,g.Key.Phase,HorizonBars=g.Key.H,g.Key.Method,
                    Days=g.Count(),Labels=g.Sum(x=>x.Value.N),Active=g.Sum(x=>x.Value.Active),Hits=g.Sum(x=>x.Value.Hits),
                    MeanDailyMoveAtr=g.Average(x=>x.Value.Move/x.Value.N),
                    MeanDailyFavorableAtr=g.Average(x=>x.Value.Favorable/x.Value.N),
                    MeanDailyAdverseAtr=g.Average(x=>x.Value.Adverse/x.Value.N),
                    MeanDailyAfterIllustrativeHurdleAtr=g.Average(x=>(x.Value.Move-.15m*x.Value.Active)/x.Value.N)});
                if(g.Key.Phase=="SELECTION")foreach(var x in g)
                {
                    var key=(item.Timeframe,g.Key.H,g.Key.Method,x.Key.Day);
                    if(!selection.TryGetValue(key,out var values))selection.Add(key,values=new());
                    values.Add((x.Value.Move-.15m*x.Value.Active)/x.Value.N);
                }
            }
        }
        var scores=selection.GroupBy(x=>new{x.Key.Tf,x.Key.H,x.Key.Method}).Select(g=>{
            var days=g.Select(x=>x.Value.Average()).ToArray();decimal mean=days.Average();
            decimal? lower=days.Length<20?null:mean-3.3m*(decimal)Math.Sqrt((double)(days.Sum(x=>(x-mean)*(x-mean))/(days.Length*(days.Length-1m))));
            return new{g.Key.Tf,g.Key.H,g.Key.Method,Days=days.Length,Mean=mean,Lower=lower};
        }).ToArray();
        var choice=scores.Where(s=>s.Lower is >0m).OrderByDescending(s=>s.Lower).FirstOrDefault();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_RECOVERED_HRC_SQP_RCP_ESTATE_1",
            Markets=seen.Select(x=>x.Item1).Distinct().Order().ToArray(),Series=seen.Count,Labels=total,Results=results,
            Selection=scores,Choice=choice?.Method??"CASH",SelectionMultiplicity=84,IllustrativeHurdleAtr=.15m,
            PriceInformationOnly=true,PortfolioEvaluated=false,HistoricalCostsCertified=false,
            IndependentConfirmationCertified=false,Orders=0,CloudActivated=false}));
        return 0;
    }
}
