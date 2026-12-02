using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;
using F=Mxm.Core.NativeForwardRegimeForecast;

// Price-information development, not funded execution. This reader verifies
// each immutable H1/M15 series before constructing any market-state label.
internal static partial class ForwardRegimeEstate
{
    const long M15=900_000L,H1=3_600_000L,Day=86_400_000L;
    const int HorizonBars=4,HistoryObservations=72;
    const string Study="OWNER_FORWARD_REGIME_ESTATE_1";
    static readonly long Selection=new DateTimeOffset(2026,5,1,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    static readonly long Later=new DateTimeOffset(2026,8,1,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    static readonly string[] Names={"BASE","SLOW","FAST","EXPANSION","ALL"};
    static readonly F.Weights[] Weights={new(0m,0m,0m,0m),new(1m,0m,0m,0m),
        new(0m,1m,0m,0m),new(0m,0m,1m,0m),new(1m,1m,1m,0m)};
    static readonly JsonSerializerOptions Options=new(){NumberHandling=JsonNumberHandling.AllowReadingFromString};
    record Item(string Symbol,string Timeframe,string File,string Sha256,int Rows);
    record Series(string Symbol,string Timeframe,NativeClosedMarketBar[] Bars);
    static string Hash(string path)
    {
        using var s=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }
    static NativeClosedMarketBar[] Read(string folder,Item i,long width)
    {
        if(Path.GetFileName(i.File)!=i.File)throw new InvalidDataException("FORWARD_ESTATE_PATH");
        string path=Path.Combine(folder,i.File);
        if(Hash(path)!=i.Sha256)throw new InvalidDataException("FORWARD_ESTATE_HASH");
        var data=JsonSerializer.Deserialize<Series>(File.ReadAllBytes(path),Options)!;
        if(data.Symbol!=i.Symbol||data.Timeframe!=i.Timeframe||data.Bars.Length!=i.Rows||
            data.Bars.Any(b=>b.OpenAt<0||b.CloseAt-b.OpenAt!=width||b.OpenAt%width!=0||b.Low<=0m||
                b.Low>Math.Min(b.Open,b.Close)||b.High<Math.Max(b.Open,b.Close)||b.TickVolume<0)||
            data.Bars.Zip(data.Bars.Skip(1)).Any(p=>p.First.CloseAt>p.Second.OpenAt))
            throw new InvalidDataException("FORWARD_ESTATE_SERIES");
        return data.Bars;
    }
    static NativeRegimeTransitionState?[] States(NativeClosedMarketBar[] fast,NativeClosedMarketBar[] slow)
    {
        var result=new NativeRegimeTransitionState?[fast.Length];
        int h=-1;
        for(int i=0;i<fast.Length;i++)
        {
            long clock=fast[i].CloseAt,at=clock+1;
            while(h+1<slow.Length&&slow[h+1].CloseAt<at)h++;
            if(i<5||h<5||slow[h].CloseAt!=clock/H1*H1)continue;
            var s=NativeRegimeTransition.Shape(slow[(h-5)..(h+1)],at,1);
            var f=NativeRegimeTransition.Shape(fast[(i-5)..(i+1)],at,1);
            if(s is not { } sv||f is not { } fv)continue;
            result[i]=new(sv.Shape,fv.Shape,sv.Expansion,null);
        }
        return result;
    }
    // A selector of probabilistic forecasts, not trades. The loss of every
    // earlier model is recorded; later choices can react only after maturity.
    sealed class Memory
    {
        readonly Queue<(long At,decimal[] Loss)> pending=new();
        readonly SortedDictionary<long,(int Count,decimal[] Sum)> daily=new();
        internal void Observe(long at,decimal[] loss)=>pending.Enqueue((at,loss));
        internal int Select(long at)
        {
            while(pending.TryPeek(out var x)&&x.At<at)
            {
                pending.Dequeue();long day=x.At/Day;
                if(!daily.TryGetValue(day,out var row))row=(0,new decimal[Names.Length]);
                for(int k=0;k<Names.Length;k++)row.Sum[k]+=x.Loss[k];
                daily[day]=(row.Count+1,row.Sum);
            }
            foreach(long d in daily.Keys.TakeWhile(d=>d<at/Day-30).ToArray())daily.Remove(d);
            if(daily.Count==0)return 0;
            return Enumerable.Range(0,Names.Length).OrderBy(k=>daily.Values.Sum(x=>x.Sum[k]/x.Count))
                .ThenBy(k=>k).First();
        }
    }
    sealed class Score
    {
        public int Eligible,Supported,Censored,Scored,PositiveDirection,NegativeDirection,ZeroDirection;
        public decimal BrierSum,DirectionalMoveBps,EffectiveDaysSum;
        readonly Dictionary<long,(int Count,decimal Brier)> daily=new();
        public void Add(long at,F.Forecast? prediction,NativeRegimeTransitionState? target,decimal? move)
        {
            Eligible++;
            if(prediction is null)return;
            Supported++;
            if(target is null||move is null){Censored++;return;}
            Scored++;decimal loss=F.Brier(prediction,target);
            BrierSum+=loss;EffectiveDaysSum+=prediction.EffectiveDays;
            long day=at/Day;var row=daily.GetValueOrDefault(day);daily[day]=(row.Count+1,row.Brier+loss);
            int sign=Math.Sign(prediction.Up-prediction.Down);
            if(sign==0)ZeroDirection++;
            else if(sign*move.Value>0m)PositiveDirection++;
            else if(sign*move.Value<0m)NegativeDirection++;
            DirectionalMoveBps+=sign*move.Value;
        }
        public object Report()=>new{Eligible,Supported,Censored,Scored,PositiveDirection,NegativeDirection,ZeroDirection,
            BrierMean=Scored==0?(decimal?)null:BrierSum/Scored,
            DayBalancedBrier=daily.Count==0?(decimal?)null:daily.Values.Average(x=>x.Brier/x.Count),
            ScoredOriginDays=daily.Count,MeanEffectiveTrainingDays=Scored==0?(decimal?)null:EffectiveDaysSum/Scored,
            MeanDirectionalCloseMoveBps=Scored==0?(decimal?)null:DirectionalMoveBps/Scored};
    }
    static string Phase(long at)=>at<Selection?"DEVELOPMENT":at<Later?"SELECTION":"LATER_EXPOSED";
    static object Evaluate(string symbol,NativeClosedMarketBar[] fast,NativeClosedMarketBar[] slow)
    {
        var states=States(fast,slow);
        var history=new Queue<F.Label>();var pending=new Queue<F.Label>();
        var memory=new Memory();var selected=new int[Names.Length];
        var scores=new Dictionary<(string Phase,string Model),Score>();
        int eligible=0,labels=0;
        Score Get(string phase,string model)
        {
            if(!scores.TryGetValue((phase,model),out var s))scores.Add((phase,model),s=new());
            return s;
        }
        for(int i=0;i<fast.Length;i++)
        {
            if(states[i] is not { } state)continue;
            long at=fast[i].CloseAt+1;eligible++;
            while(pending.TryPeek(out var l)&&l.AvailableAt<at)
            {
                history.Enqueue(pending.Dequeue());
                while(history.Count>HistoryObservations)history.Dequeue();
            }
            int pick=memory.Select(at);selected[pick]++;
            var q=new F.Query(symbol,"MARKET_STATE",1,at,HorizonBars*M15,state);
            var predictions=Weights.Select(w=>F.Predict(history,q,w)).ToArray();
            // The future target is read only after forecasts have been formed.
            // No label spanning an unwitnessed interval is constructed.
            int j=i+HorizonBars;NativeRegimeTransitionState? target=null;decimal? move=null;
            if(j<fast.Length&&fast[j].CloseAt-fast[i].CloseAt==HorizonBars*M15&&states[j] is { } t)
            {
                bool continuous=true;
                for(int k=i+1;k<=j;k++)if(fast[k-1].CloseAt!=fast[k].OpenAt)continuous=false;
                if(continuous)
                {
                    target=t;move=10_000m*(fast[j].Close-fast[i].Close)/fast[i].Close;
                    long mature=fast[j].CloseAt+1;
                    pending.Enqueue(new(symbol+"/"+at,symbol,"MARKET_STATE",1,at,mature,mature,state,t));
                    labels++;
                    if(predictions.All(p=>p is not null))
                        memory.Observe(mature,predictions.Select(p=>F.Brier(p!,t)).ToArray());
                }
            }
            foreach(string phase in new[]{"ALL",Phase(at)})
            {
                for(int k=0;k<Names.Length;k++)Get(phase,Names[k]).Add(at,predictions[k],target,move);
                Get(phase,"ADAPTIVE_PRIOR_BRIER").Add(at,predictions[pick],target,move);
            }
        }
        return new{Symbol=symbol,Eligible=eligible,ConstructedLabels=labels,
            AdaptiveSelections=Names.Select((n,i)=>new{Model=n,Count=selected[i]}),
            Scores=scores.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Model)
                .Select(x=>new{x.Key.Phase,x.Key.Model,Metrics=x.Value.Report()})};
    }
    public static int Run(string folder,string output)
    {
        string path=Path.Combine(folder,"manifest.json");
        var items=JsonSerializer.Deserialize<Item[]>(File.ReadAllBytes(path),Options)!;
        if(items.Select(i=>(i.Symbol,i.Timeframe)).Distinct().Count()!=items.Length||
            items.Select(i=>i.Symbol).Distinct().Count()!=111)
            throw new InvalidDataException("FORWARD_ESTATE_MANIFEST");
        var results=new List<object>();var missing=new List<string>();
        foreach(var group in items.GroupBy(i=>i.Symbol).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            var h=group.SingleOrDefault(i=>i.Timeframe=="H1");var m=group.SingleOrDefault(i=>i.Timeframe=="M15");
            if(h is null||m is null){missing.Add(group.Key);continue;}
            var fast=Read(folder,m,M15);var slow=Read(folder,h,H1);
            results.Add(Evaluate(group.Key,fast,slow));
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study,ManifestSha256=Hash(path),
            HorizonMinutes=60,HistoryObservations,AdaptiveLossDays=30,
            InventoryMarkets=111,EvaluatedMarkets=results.Count,MissingPairedSeries=missing,
            Results=results,PriceInformationOnly=true,PortfolioEvaluated=false,
            IndependentConfirmationCertified=false,Orders=0,CloudActivated=false}));
        return 0;
    }
}
