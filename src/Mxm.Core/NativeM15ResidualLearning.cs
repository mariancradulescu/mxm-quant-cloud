using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;

// A closed intrahour path feature on the same physical H1 origin and scale.
// Four incomplete, misaligned or inconsistent sub-bars are not substituted.
internal static class NativeM15ResidualFeature
{
    internal const long Quarter=900_000L, Hour=3_600_000L;
    static bool Valid(NativeClosedMarketBar b,long duration)=>b.OpenAt>0&&
        b.CloseAt-b.OpenAt==duration&&b.Low>0m&&b.Open>=b.Low&&b.Close>=b.Low&&
        b.High>=Math.Max(b.Open,b.Close)&&b.TickVolume>=0;
    internal static decimal? Read(NativeClosedMarketBar hour,decimal scale,long decisionAt,
        IReadOnlyDictionary<long,NativeClosedMarketBar> quarters)
    {
        if(!Valid(hour,Hour)||hour.CloseAt>=decisionAt||scale<=0m)return null;
        var q=new NativeClosedMarketBar[4];
        for(int i=0;i<4;i++)
        {
            long close=hour.OpenAt+(i+1)*Quarter;
            if(!quarters.TryGetValue(close,out var b)||b.CloseAt!=close||!Valid(b,Quarter))return null;
            q[i]=b;
        }
        if(q[0].Open!=hour.Open||q[3].Close!=hour.Close||
            q.Max(b=>b.High)!=hour.High||q.Min(b=>b.Low)!=hour.Low)return null;
        return ((q[3].Close-q[2].Close)-(q[2].Close-q[0].Open)/3m)/scale;
    }
}
internal sealed record NativeM15ResidualFeedback(long Origin,long AvailableAt,decimal Shape,decimal Residual);
internal sealed record NativeM15ResidualFit(int Rows,int Days,long LatestAvailableAt,
    decimal MeanShape,decimal Bias,decimal Slope)
{
    internal decimal Correction(decimal shape)=>Bias+Slope*(shape-MeanShape);
}
// State is exactly reconstructible from the mature historical prefix. Daily
// sufficient statistics assign equal information mass to each completed day.
// A bias-only comparator separates generic recalibration from M15 information.
internal sealed class NativeM15ResidualLearning
{
    const long Day=86_400_000L;
    sealed class Moments
    {
        internal int N;
        internal decimal X,Y,XX,XY;
        internal void Add(NativeM15ResidualFeedback f)
        {N++;X+=f.Shape;Y+=f.Residual;XX+=f.Shape*f.Shape;XY+=f.Shape*f.Residual;}
    }
    readonly Dictionary<long,Moments> days=new();
    readonly HashSet<long> origins=new();
    long latest;
    internal void Observe(NativeM15ResidualFeedback f,long completedDayCutoff)
    {
        if(completedDayCutoff%Day!=0||f.Origin<=0||f.AvailableAt<=f.Origin||
            f.AvailableAt>=completedDayCutoff||!origins.Add(f.Origin))
            throw new ArgumentException("M15_RESIDUAL_MATURITY_OR_DUPLICATE");
        long day=f.AvailableAt/Day;
        if(!days.TryGetValue(day,out var m))days.Add(day,m=new());
        m.Add(f);latest=Math.Max(latest,f.AvailableAt);
    }
    internal NativeM15ResidualFit? Fit(long completedDayCutoff)
    {
        if(completedDayCutoff%Day!=0||latest>=completedDayCutoff)
            throw new ArgumentException("M15_RESIDUAL_FIT_CLOCK");
        if(days.Count<3||origins.Count<16)return null;
        decimal x=days.Values.Average(d=>d.X/d.N),y=days.Values.Average(d=>d.Y/d.N);
        decimal variance=Math.Max(0m,days.Values.Average(d=>d.XX/d.N)-x*x);
        decimal covariance=days.Values.Average(d=>d.XY/d.N)-x*y;
        // Registered regularizer, decaying with independent day support.
        // No fitted evaluation outcome or retrospective model selection.
        decimal slope=covariance/(variance+1m/days.Count);
        return new(origins.Count,days.Count,latest,x,y,slope);
    }
}
