using System.Text.Json;
using Mxm.Core;
using F=Mxm.Core.NativeForwardRegimeForecast;
using P=Mxm.Core.NativeForwardPathTarget;

internal static partial class ForwardRegimeEstate
{
    const string PathStudy="OWNER_STRICT_FORWARD_PATH_1";
    static readonly int[] PathHorizons={1,4,12};
    static readonly string[] PathModels={"BASE","ALL","EXACT_TRANSITION","PERSISTENCE"};
    static readonly F.Weights NoWeights=new(0m,0m,0m,0m),AllWeights=new(1m,1m,1m,0m);

    // All models receive the same past eligible labels. Exact transition
    // support is logged separately; absent cells revert to the base model.
    static F.Forecast? Exact(Queue<F.Label> history,F.Query q)
        =>F.Predict(history.Where(x=>x.Origin==q.Origin),q,NoWeights);

    sealed class PathMemory
    {
        readonly Queue<(long At,decimal[] Loss)> pending=new();
        readonly SortedDictionary<long,(int Count,decimal[] Sum)> daily=new();
        internal void Observe(long at,decimal[] losses)=>pending.Enqueue((at,losses));
        internal decimal[] WeightsAt(long at)
        {
            while(pending.TryPeek(out var x)&&x.At<at)
            {
                pending.Dequeue();long day=x.At/Day;
                if(!daily.TryGetValue(day,out var row))row=(0,new decimal[PathModels.Length]);
                for(int k=0;k<row.Sum.Length;k++)row.Sum[k]+=x.Loss[k];
                daily[day]=(row.Count+1,row.Sum);
            }
            foreach(long d in daily.Keys.TakeWhile(d=>d<at/Day-30).ToArray())daily.Remove(d);
            var losses=Enumerable.Range(0,PathModels.Length)
                .Select(k=>daily.Values.Sum(x=>x.Sum[k]/x.Count)).ToArray();
            decimal best=losses.Min();
            var mass=losses.Select(x=>(decimal)Math.Exp(-(double)(x-best))).ToArray();
            decimal sum=mass.Sum();return mass.Select(x=>x/sum).ToArray();
        }
    }

    static F.Forecast Blend(F.Forecast[] predictions,decimal[] weights)
    {
        var baseline=predictions[0];
        return baseline with{Cells=Enumerable.Range(0,21).Select(i=>baseline.Cells[i] with
            {Probability=predictions.Select((p,k)=>p.Cells[i].Probability*weights[k]).Sum()}).ToArray()};
    }

    sealed class PathScore
    {
        int eligible,scored,censored,positive,negative,neutral,active;
        decimal brier,move,favorable,adverse,weightSum;
        readonly Dictionary<long,(int Count,decimal Sum)> daily=new();
        internal void Add(long at,F.Forecast? f,NativeRegimeTransitionState? target,P.Path? path,decimal weight)
        {
            eligible++;weightSum+=weight;
            if(f is null)return;
            if(target is null||path is null){censored++;return;}
            scored++;decimal loss=F.Brier(f,target);brier+=loss;
            long day=at/Day;var row=daily.GetValueOrDefault(day);daily[day]=(row.Count+1,row.Sum+loss);
            int side=Math.Sign(f.Up-f.Down);
            if(side==0){neutral++;return;}
            active++;decimal signed=side*path.CloseMoveBps;move+=signed;
            if(signed>0m)positive++;else if(signed<0m)negative++;
            favorable+=side>0?path.UpBps:path.DownBps;
            adverse+=side>0?path.DownBps:path.UpBps;
        }
        internal object Report()=>new{Eligible=eligible,Scored=scored,Censored=censored,ActiveDirections=active,
            PositiveSigned=positive,NegativeSigned=negative,NeutralDirections=neutral,ScoredDays=daily.Count,
            BrierMean=scored==0?(decimal?)null:brier/scored,
            DayBalancedBrier=daily.Count==0?(decimal?)null:daily.Values.Average(x=>x.Sum/x.Count),
            MeanSignedPriceProxyBps=scored==0?(decimal?)null:move/scored,
            MeanFavorableExcursionBps=active==0?(decimal?)null:favorable/active,
            MeanAdverseExcursionBps=active==0?(decimal?)null:adverse/active,
            MeanAdaptiveWeight=eligible==0?(decimal?)null:weightSum/eligible};
    }

    static object StrictPath(string symbol,NativeClosedMarketBar[] fast,NativeRegimeTransitionState?[] states,int horizon)
    {
        var history=new Queue<F.Label>();var pending=new Queue<F.Label>();
        var memory=new PathMemory();var score=new Dictionary<(string Phase,string Model),PathScore>();
        int eligible=0,labels=0,exactSupport=0;
        PathScore Get(string phase,string name)
        {
            if(!score.TryGetValue((phase,name),out var s))score.Add((phase,name),s=new());
            return s;
        }
        for(int i=2*horizon-1;i<fast.Length;i++)
        {
            if(states[i] is not { } state)continue;
            long at=fast[i].CloseAt+1;
            var recent=P.Describe(fast[(i-horizon+1)..(i+1)],M15);
            var older=P.Describe(fast[(i-2*horizon+1)..(i-horizon+1)],M15);
            if(recent is null||older is null||older.EndAt!=recent.StartAt)continue;
            eligible++;
            while(pending.TryPeek(out var ready)&&ready.AvailableAt<at)
            {
                history.Enqueue(pending.Dequeue());
                while(history.Count>HistoryObservations)history.Dequeue();
            }
            var q=new F.Query(symbol,"STRICT_PATH",1,at,(horizon+1)*M15,state);
            var baseline=F.Predict(history,q,NoWeights);
            var all=F.Predict(history,q,AllWeights);
            var exact=Exact(history,q);if(exact is not null)exactSupport++;
            var persist=P.Point(P.Category(recent,Math.Sign(recent.RangeBps-older.RangeBps)),at);
            F.Forecast?[] forecasts={baseline,all,exact??baseline,persist};
            decimal[] weights=memory.WeightsAt(at);
            F.Forecast? mixed=forecasts.All(x=>x is not null)?Blend(forecasts.Select(x=>x!).ToArray(),weights):null;
            // Deliberately skip the bar whose open precedes decision by 1ms.
            // Every OHLC element of the target lies after the decision.
            int first=i+2,last=i+horizon+1;
            NativeRegimeTransitionState? target=null;P.Path? path=null;
            if(last<fast.Length&&fast[first].OpenAt==fast[i].CloseAt+M15&&
                fast[i+1].OpenAt==fast[i].CloseAt&&fast[i+1].CloseAt==fast[first].OpenAt&&
                P.Subsequent(fast[first..(last+1)],recent,at,M15) is { } realized)
            {
                path=realized.Path;target=P.Category(path,realized.Expansion);
                long maturity=path.EndAt+1;
                pending.Enqueue(new(symbol+"/"+at,symbol,"STRICT_PATH",1,at,maturity,maturity,state,target));
                labels++;
                if(mixed is not null)
                    memory.Observe(maturity,forecasts.Select(x=>F.Brier(x!,target)).ToArray());
            }
            // Only compare models on the same baseline-supported decisions.
            foreach(string phase in new[]{"ALL",Phase(at)})
            {
                for(int k=0;k<PathModels.Length;k++)Get(phase,PathModels[k]).Add(at,baseline is null?null:forecasts[k],target,path,weights[k]);
                Get(phase,"ADAPTIVE_MIXTURE").Add(at,mixed,target,path,1m);
            }
        }
        return new{HorizonMinutes=horizon*15,DecisionToTargetEndMinutes=(horizon+1)*15,Eligible=eligible,
            ConstructedLabels=labels,ExactTransitionSupported=exactSupport,
            Scores=score.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Model)
                .Select(x=>new{x.Key.Phase,x.Key.Model,Metrics=x.Value.Report()})};
    }

    // Same 60-minute state target as study 1, with matched persistence
    // and exact conditional transitions. No new portfolio is implied.
    static object StateBenchmarks(string symbol,NativeClosedMarketBar[] fast,NativeRegimeTransitionState?[] states)
    {
        var history=new Queue<F.Label>();var pending=new Queue<F.Label>();
        var scores=new Dictionary<(string Phase,string Model),Score>();
        int eligible=0,exactSupport=0;
        Score Get(string phase,string name)
        {
            if(!scores.TryGetValue((phase,name),out var s))scores.Add((phase,name),s=new());
            return s;
        }
        for(int i=0;i<fast.Length;i++)
        {
            if(states[i] is not { } state)continue;
            long at=fast[i].CloseAt+1;eligible++;
            while(pending.TryPeek(out var ready)&&ready.AvailableAt<at)
            {
                history.Enqueue(pending.Dequeue());
                while(history.Count>HistoryObservations)history.Dequeue();
            }
            var q=new F.Query(symbol,"MARKET_STATE",1,at,HorizonBars*M15,state);
            var baseline=F.Predict(history,q,NoWeights);var all=F.Predict(history,q,AllWeights);
            var exact=Exact(history,q);if(exact is not null)exactSupport++;
            F.Forecast?[] forecasts={baseline,all,exact??baseline,P.Point(state,at)};
            int j=i+HorizonBars;NativeRegimeTransitionState? target=null;decimal? move=null;
            if(j<fast.Length&&fast[j].CloseAt-fast[i].CloseAt==HorizonBars*M15&&states[j] is { } t&&
                Enumerable.Range(i+1,HorizonBars).All(k=>fast[k-1].CloseAt==fast[k].OpenAt))
            {
                target=t;move=10_000m*(fast[j].Close-fast[i].Close)/fast[i].Close;
                long mature=fast[j].CloseAt+1;
                pending.Enqueue(new(symbol+"/"+at,symbol,"MARKET_STATE",1,at,mature,mature,state,t));
            }
            foreach(string phase in new[]{"ALL",Phase(at)})
                for(int k=0;k<PathModels.Length;k++)Get(phase,PathModels[k]).Add(at,baseline is null?null:forecasts[k],target,move);
        }
        return new{Eligible=eligible,ExactTransitionSupported=exactSupport,
            Scores=scores.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Model)
                .Select(x=>new{x.Key.Phase,x.Key.Model,Metrics=x.Value.Report()})};
    }

    public static int RunStrictPath(string folder,string output)
    {
        string path=Path.Combine(folder,"manifest.json");
        var items=JsonSerializer.Deserialize<Item[]>(File.ReadAllBytes(path),Options)!;
        if(items.Select(i=>(i.Symbol,i.Timeframe)).Distinct().Count()!=items.Length||
            items.Select(i=>i.Symbol).Distinct().Count()!=111)
            throw new InvalidDataException("STRICT_PATH_MANIFEST");
        var results=new List<object>();var missing=new List<string>();
        foreach(var group in items.GroupBy(i=>i.Symbol).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            var h=group.SingleOrDefault(i=>i.Timeframe=="H1");var m=group.SingleOrDefault(i=>i.Timeframe=="M15");
            if(h is null||m is null){missing.Add(group.Key);continue;}
            var fast=Read(folder,m,M15);var slow=Read(folder,h,H1);var states=States(fast,slow);
            results.Add(new{Symbol=group.Key,StateBenchmarks=StateBenchmarks(group.Key,fast,states),
                StrictPaths=PathHorizons.Select(n=>StrictPath(group.Key,fast,states,n)).ToArray()});
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=PathStudy,ManifestSha256=Hash(path),
            InventoryMarkets=111,EvaluatedMarkets=results.Count,MissingPairedSeries=missing,
            PathHorizonsMinutes=PathHorizons.Select(n=>n*15).ToArray(),HistoryObservations,AdaptiveLossDays=30,
            EntryProxy="FIRST_BAR_OPEN_STRICTLY_AFTER_DECISION",PriceInformationOnly=true,PortfolioEvaluated=false,
            Results=results,IndependentConfirmationCertified=false,Orders=0,CloudActivated=false}));
        return 0;
    }
}
