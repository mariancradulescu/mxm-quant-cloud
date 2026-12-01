namespace Mxm.Core;

// Joint empirical distribution of actual observed bar paths. A price path is
// not an executable bid/ask path; no assumed intrabar ordering, fill or NET.
internal enum NativeTrajectoryTouch { Neither, TargetFirst, StopFirst, Ambiguous }
internal sealed record NativeTrajectoryPath(decimal[] Highs,decimal[] Lows,decimal Terminal)
{
    internal decimal Up => Math.Max(0m,Highs.Max());
    internal decimal Down => Math.Max(0m,-Lows.Min());
    internal decimal Favorable(int side)=>side==1?Up:Down;
    internal decimal Adverse(int side)=>side==1?Down:Up;
    internal NativeTrajectoryTouch Touch(int side,decimal target,decimal stop)
    {
        if((side!=1&&side!=-1)||target<=0m||stop<=0m)throw new ArgumentException("TRAJECTORY_BOUNDARY");
        for(int i=0;i<Highs.Length;i++)
        {
            bool t=side==1?Highs[i]>=target:Lows[i]<=-target;
            bool s=side==1?Lows[i]<=-stop:Highs[i]>=stop;
            if(t&&s)return NativeTrajectoryTouch.Ambiguous;
            if(t)return NativeTrajectoryTouch.TargetFirst;
            if(s)return NativeTrajectoryTouch.StopFirst;
        }
        return NativeTrajectoryTouch.Neither;
    }
}
internal sealed record NativeTrajectoryObservation(long At,long AvailableAt,decimal?[] Features,NativeTrajectoryPath Path);
internal sealed record NativeTrajectoryDistribution(NativeTrajectoryPath[] Paths,decimal[] Weights,int Samples,int Days,long LatestAvailableAt)
{
    internal decimal Mean(Func<NativeTrajectoryPath,decimal> value)
        =>Paths.Select((p,i)=>value(p)*Weights[i]).Sum();
    internal decimal Quantile(Func<NativeTrajectoryPath,decimal> value,decimal q)
    {
        if(q<0m||q>1m)throw new ArgumentException("TRAJECTORY_QUANTILE");
        decimal cumulative=0m;var pairs=Paths.Select((p,i)=>(Value:value(p),Weight:Weights[i])).OrderBy(x=>x.Value).ToArray();
        foreach(var x in pairs){cumulative+=x.Weight;if(cumulative>=q)return x.Value;}
        return pairs[^1].Value;
    }
    internal decimal Probability(Func<NativeTrajectoryPath,bool> test)=>Mean(p=>test(p)?1m:0m);
    internal decimal[] TouchProbabilities(int side,decimal target,decimal stop)
        =>Enum.GetValues<NativeTrajectoryTouch>().Select(t=>Probability(p=>p.Touch(side,target,stop)==t)).ToArray();
    // Bounds on a normalized bar-price proxy, NOT realized R or expected EUR.
    // In a both-hit bar order is unknown; bracket the two possible outcomes.
    internal (decimal Lower,decimal Upper) BoundaryProxy(int side,decimal target,decimal stop)
    {
        decimal Pay(NativeTrajectoryPath p,bool upper)=>p.Touch(side,target,stop) switch
        {
            NativeTrajectoryTouch.TargetFirst=>target,
            NativeTrajectoryTouch.StopFirst=>-stop,
            NativeTrajectoryTouch.Ambiguous=>upper?target:-stop,
            _=>side*p.Terminal
        };
        return (Mean(p=>Pay(p,false)),Mean(p=>Pay(p,true)));
    }
}

internal static class NativeConditionalTrajectory
{
    internal const long Hour=3_600_000L,Day=86_400_000L;
    internal static readonly int[] Masks={0,3,4,7};
    internal static int[] Columns(int mask)
    {
        if(mask<0||mask>7)throw new ArgumentException("TRAJECTORY_MASK");
        return new[]{0}.Concat((mask&1)!=0?new[]{1,2}:Array.Empty<int>())
            .Concat((mask&2)!=0?new[]{3,4}:Array.Empty<int>())
            .Concat((mask&4)!=0?new[]{5,6}:Array.Empty<int>()).ToArray();
    }
    internal static bool Supports(decimal?[] features,int mask)=>features.Length==7&&Columns(mask).All(i=>features[i].HasValue);
    // Same exact training rows for the conditional and unconditional control;
    // all labels must mature strictly before the decision. Conditional kernel
    // uses day-balanced weights, empirical scales and fixed 1/2 shrinkage to
    // the same-support empirical distribution. No universal admission gate.
    internal static NativeTrajectoryDistribution? Estimate(IEnumerable<NativeTrajectoryObservation> observations,
        decimal?[] target,long at,int mask,bool conditional,int? commonMask=null)
    {
        int required=commonMask??mask;
        if((required&mask)!=mask||!Supports(target,required))return null;
        var rows=observations.Where(r=>r.At<r.AvailableAt&&r.AvailableAt<at&&
            r.At>=at-8*Day&&Supports(r.Features,required)).OrderBy(r=>r.At).TakeLast(72).ToArray();
        if(rows.Select(r=>r.At).Distinct().Count()!=rows.Length)throw new ArgumentException("TRAJECTORY_DUPLICATE_STATE");
        var counts=rows.GroupBy(x=>x.AvailableAt/Day).ToDictionary(g=>g.Key,g=>g.Count());
        if(rows.Length<12||counts.Count<3)return null; // registered pilot support, not a universal threshold
        var baseline=rows.Select(r=>1m/counts.Count/counts[r.AvailableAt/Day]).ToArray();
        decimal[] weights=baseline;
        if(conditional)
        {
            var cols=Columns(mask);var centers=cols.Select(k=>rows.Select((r,i)=>r.Features[k]!.Value*baseline[i]).Sum()).ToArray();
            var scales=cols.Select((k,j)=>rows.Select((r,i)=>Math.Abs(r.Features[k]!.Value-centers[j])*baseline[i]).Sum()).ToArray();
            var kernel=rows.Select((r,i)=>
            {
                decimal distance=0m;int used=0;
                for(int j=0;j<cols.Length;j++)
                {
                    if(scales[j]<=0m)continue;
                    distance+=Math.Min(100m,Math.Abs(r.Features[cols[j]]!.Value-target[cols[j]]!.Value)/scales[j]);used++;
                }
                return baseline[i]/(1m+(used==0?0m:distance/used));
            }).ToArray();
            decimal total=kernel.Sum();
            weights=kernel.Select((v,i)=>(baseline[i]+v/total)/2m).ToArray();
        }
        decimal norm=weights.Sum();
        weights=weights.Select(w=>w/norm).ToArray();
        // Keep exact total mass, avoiding false negative mass or probability >1.
        weights[^1]+=1m-weights.Sum();
        return new(rows.Select(r=>r.Path).ToArray(),weights,rows.Length,counts.Count,rows.Max(r=>r.AvailableAt));
    }

    static bool Valid(NativeClosedMarketBar b)=>b.CloseAt-b.OpenAt==Hour&&b.Low>0m&&
        b.Open>=b.Low&&b.Open<=b.High&&b.Close>=b.Low&&b.Close<=b.High;
    static decimal Range(NativeClosedMarketBar b,decimal prior)=>Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-prior),Math.Abs(b.Low-prior)));

    // Precomputed index is an efficiency aid, not information access: features
    // at a given state only inspect bars ending at or before that state;
    // prospective distribution fitting filters label availability explicitly.
    internal sealed class Market
    {
        readonly NativeClosedMarketBar[] bars;
        readonly Dictionary<long,int> byClose;
        readonly decimal?[][] features;
        readonly decimal[] ranges;
        readonly Dictionary<int,NativeTrajectoryObservation[]> observations=new();
        internal string Symbol { get; }
        internal Market(NativeSourceSeries local,NativeSourceSeries[] series)
        {
            Symbol=local.Symbol;bars=local.Bars;
            if(bars.Zip(bars.Skip(1)).Any(p=>p.First.CloseAt>=p.Second.CloseAt))throw new ArgumentException("TRAJECTORY_BAR_ORDER");
            byClose=bars.Select((b,i)=>(b.CloseAt,i)).ToDictionary(x=>x.CloseAt,x=>x.i);
            features=new decimal?[bars.Length][];ranges=new decimal[bars.Length];
            var peers=local.AssetClass is null?Array.Empty<(string Class,Dictionary<long,NativeClosedMarketBar> Bars)>():
                series.Where(s=>s.Symbol!=local.Symbol&&s.AssetClass is not null).Select(s=>(Class:s.AssetClass!,
                    Bars:s.Bars.Where(Valid).ToDictionary(b=>b.CloseAt))).ToArray();
            bool Contiguous(int i,int back)=>i>=back&&Enumerable.Range(i-back,back+1).All(j=>Valid(bars[j]))&&
                Enumerable.Range(i-back+1,back).All(j=>bars[j-1].CloseAt==bars[j].OpenAt);
            for(int i=0;i<bars.Length;i++)
            {
                var x=new decimal?[7];features[i]=x;
                if(!Contiguous(i,1))continue;
                var b=bars[i];decimal range=Range(b,bars[i-1].Close);if(range<=0m)continue;
                ranges[i]=range;x[0]=(b.Close-bars[i-1].Close)/range;
                if(Contiguous(i,12))
                {
                    decimal path=Enumerable.Range(i-11,12).Sum(j=>Math.Abs(bars[j].Close-bars[j-1].Close));
                    x[1]=(b.Close-bars[i-4].Close)/range;
                    x[2]=path>0m?(b.Close-bars[i-12].Close)/path:0m;
                }
                if(Contiguous(i,7))
                {
                    decimal activity=bars.Skip(i-6).Take(6).Average(z=>(decimal)z.TickVolume);
                    decimal oldRange=Enumerable.Range(i-6,6).Average(j=>Range(bars[j],bars[j-1].Close));
                    if(activity>0m&&oldRange>0m){x[3]=b.TickVolume/activity-1m;x[4]=range/oldRange-1m;}
                }
                if(peers.Length>0)
                {
                    var aligned=peers.Where(p=>p.Bars.TryGetValue(b.CloseAt,out var q)&&q.OpenAt==b.OpenAt).ToArray();
                    var same=aligned.Where(p=>p.Class==local.AssetClass).ToArray();
                    var other=aligned.Where(p=>p.Class!=local.AssetClass).GroupBy(p=>p.Class).ToArray();
                    decimal Move(Dictionary<long,NativeClosedMarketBar> dict){var q=dict[b.CloseAt];return (q.Close-q.Open)/q.Open;}
                    if(same.Length>=2&&other.Length>=2)
                    {x[5]=same.Average(p=>Move(p.Bars))*b.Close/range;x[6]=other.Average(g=>g.Average(p=>Move(p.Bars)))*b.Close/range;}
                }
            }
            foreach(int h in new[]{1,2})
            {
                var rows=new List<NativeTrajectoryObservation>();
                for(int i=0;i+h<bars.Length;i++)
                    if(PathAt(i,h) is { } path)
                        rows.Add(new(bars[i].CloseAt,bars[i+h].CloseAt,features[i],path));
                observations.Add(h,rows.ToArray());
            }
        }
        NativeTrajectoryPath? PathAt(int i,int horizon)
        {
            if(i<0||i+horizon>=bars.Length||ranges[i]<=0m)return null;
            var future=bars.Skip(i+1).Take(horizon).ToArray();
            if(future.Any(b=>!Valid(b))||future[0].OpenAt!=bars[i].CloseAt||
                future.Zip(future.Skip(1)).Any(p=>p.First.CloseAt!=p.Second.OpenAt))return null;
            decimal close=bars[i].Close,range=ranges[i];
            return new(future.Select(b=>(b.High-close)/range).ToArray(),future.Select(b=>(b.Low-close)/range).ToArray(),(future[^1].Close-close)/range);
        }
        internal (decimal?[] Features,decimal Range,decimal Close)? State(long closeAt,long at)
            =>closeAt<at&&byClose.TryGetValue(closeAt,out int i)&&ranges[i]>0m?(features[i],ranges[i],bars[i].Close):null;
        internal NativeTrajectoryPath? Outcome(long closeAt,int horizon)
            =>byClose.TryGetValue(closeAt,out int i)?PathAt(i,horizon):null;
        internal NativeTrajectoryDistribution? Forecast(long closeAt,long at,int horizon,int mask,bool conditional,int? commonMask=null)
        {
            if(!observations.TryGetValue(horizon,out var rows)||State(closeAt,at) is not { } target)return null;
            // Binary-search chronological states for the recent window, then
            // use Estimate's strict label-availability and support checks.
            int lo=0,hi=rows.Length;long start=at-8*Day;
            while(lo<hi){int m=lo+(hi-lo)/2;if(rows[m].At<start)lo=m+1;else hi=m;}
            return Estimate(rows.Skip(lo).TakeWhile(r=>r.At<at),target.Features,at,mask,conditional,commonMask);
        }
    }
}
