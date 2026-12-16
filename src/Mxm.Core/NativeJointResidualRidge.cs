using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Joint common-base residual fit, not a sum of separately fitted corrections.
// Explicit missingness channels. Decayed sufficient statistics; a daily
// coefficient snapshot is computed only from labels strictly mature before it.
internal sealed class NativeJointResidualRidge
{
    internal sealed record Prediction(double Value,bool Ready,long LatestMaturity,int MatureRows,int ObservedChannels,
        double DecisionMass,double EffectiveSampleSize,double SnapshotMassAtDecision,long SnapshotAt,
        double SnapshotEffectiveSampleSize,int CurrentMatureRows,int CurrentMatureDays,long CurrentLatestMaturity);
    sealed record Row(double[] X,double Y,long Origin);
    readonly string[] keys;
    readonly Dictionary<string,int> columns;
    readonly double[,] xx;
    readonly double[] xy;
    readonly double halfLifeDays,lambda;
    readonly PriorityQueue<Row,long> pending=new();
    readonly HashSet<long> days=new();
    double mass,squaredMass,fitMass,fitEffectiveSize;
    long clock,lastMature,statisticsAt=-1,fitDay=-1,fitMature,fitAt;
    int rows,fitRows;
    double[]? coefficients;
    internal NativeJointResidualRidge(string[] features,double halfLifeDays,double lambda)
    {
        if(features.Distinct(StringComparer.Ordinal).Count()!=features.Length||halfLifeDays<=0||!double.IsFinite(halfLifeDays)||lambda<=0||
            !double.IsFinite(lambda))throw new ArgumentException("JOINT_RIDGE_CONFIGURATION");
        keys=features.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        columns=keys.Select((k,i)=>(k,i)).ToDictionary(x=>x.k,x=>x.i,StringComparer.Ordinal);
        this.halfLifeDays=halfLifeDays;this.lambda=lambda;
        int n=2+2*keys.Length;xx=new double[n,n];xy=new double[n];
    }
    double Decay(long elapsed)=>Math.Pow(.5,elapsed/(86400000d*halfLifeDays));
    void Advance(long at)
    {
        if(statisticsAt>=0)
        {
            if(at<statisticsAt)throw new ArgumentException("JOINT_RIDGE_STATISTICS_CLOCK");
            double decay=Decay(at-statisticsAt);
            mass*=decay;squaredMass*=decay*decay;
            for(int i=0;i<xy.Length;i++){xy[i]*=decay;for(int j=0;j<=i;j++)xx[i,j]*=decay;}
        }
        statisticsAt=at;
    }
    void Add(Row row,long at)
    {
        Advance(at);lastMature=at;mass+=1;squaredMass+=1;rows++;days.Add(row.Origin/86400000L);
        for(int i=0;i<xy.Length;i++)
        {
            xy[i]+=row.X[i]*row.Y;
            for(int j=0;j<=i;j++)xx[i,j]+=row.X[i]*row.X[j];
        }
    }
    double[] Fit()
    {
        int n=xy.Length;
        var scale=Enumerable.Range(0,n).Select(i=>Math.Max(1e-8,Math.Sqrt(Math.Max(0,xx[i,i]/mass)))).ToArray();
        var a=new double[n,n+1];
        for(int i=0;i<n;i++)
        {
            for(int j=0;j<n;j++)
                a[i,j]=xx[Math.Max(i,j),Math.Min(i,j)]/(mass*scale[i]*scale[j])+(i==j?(i==0?lambda*.01:lambda):0);
            a[i,n]=xy[i]/(mass*scale[i]);
        }
        for(int i=0;i<n;i++)
        {
            double d=a[i,i];if(!(d>0&&double.IsFinite(d)))throw new ArgumentException("JOINT_RIDGE_PIVOT");
            for(int j=i;j<=n;j++)a[i,j]/=d;
            for(int k=0;k<n;k++)if(k!=i)
            {
                double f=a[k,i];for(int j=i;j<=n;j++)a[k,j]-=f*a[i,j];
            }
        }
        var result=Enumerable.Range(0,n).Select(i=>a[i,n]/scale[i]).ToArray();
        if(result.Any(x=>!double.IsFinite(x)))throw new ArgumentException("JOINT_RIDGE_NONFINITE");
        return result;
    }
    internal Prediction Observe(long decision,long available,double own,double baseline,
        NativeDonorCorrection.Feature[] features,double? actual)
    {
        if(decision<=clock||available<decision||!double.IsFinite(own)||!double.IsFinite(baseline)||
            features.Any(f=>!double.IsFinite(f.Value))||
            features.Select(f=>f.Key).Distinct(StringComparer.Ordinal).Count()!=features.Length)
            throw new ArgumentException("JOINT_RIDGE_CLOCK_FEATURES");
        clock=decision;
        while(pending.TryPeek(out var r,out long at)&&at<decision){pending.Dequeue();Add(r,at);}
        Advance(decision);
        long day=decision/86400000L;
        if(fitDay!=day)
        {
            fitDay=day;fitRows=rows;fitMature=lastMature;fitAt=decision;fitMass=mass;
            fitEffectiveSize=squaredMass>0?mass*mass/squaredMass:0;
            coefficients=rows>=24&&days.Count>=5&&mass>=4?Fit():null;
        }
        // Daily coefficients retain their own support; arrivals after the fit
        // cannot retrospectively support those coefficients. No same-day refit.
        double snapshotMass=fitMass*Decay(decision-fitAt);
        bool ready=coefficients is not null&&snapshotMass>=4;
        double effectiveSize=squaredMass>0?mass*mass/squaredMass:0;
        var x=new double[xy.Length];x[0]=1;x[1]=own;
        int known=0;
        foreach(var f in features)if(columns.TryGetValue(f.Key,out int i))
        {x[2+2*i]=f.Value;x[3+2*i]=1;known++;}
        double result=baseline+(ready?coefficients!.Select((b,i)=>b*x[i]).Sum():0);
        if(!double.IsFinite(result))throw new ArgumentException("JOINT_RIDGE_PREDICTION");
        if(actual is double y)
        {
            if(!double.IsFinite(y))throw new ArgumentException("JOINT_RIDGE_LABEL");
            pending.Enqueue(new(x,y-baseline,decision),available);
        }
        return new(result,ready,fitMature,fitRows,known,mass,effectiveSize,snapshotMass,fitAt,
            fitEffectiveSize,rows,days.Count,lastMature);
    }
    internal static void SelfTest()
    {
        const long day=86400000L;
        var f=new NativeJointResidualRidge(new[]{"A","B"},30,.01);
        for(int i=1;i<=120;i++)
        {
            double a=i%2==0?1:-1,b=i%3==0?1:-1;
            f.Observe(i*day,i*day+1,0,1,new[]{new NativeDonorCorrection.Feature("A","A",a),new NativeDonorCorrection.Feature("B","B",b)},1+2*a-3*b);
        }
        var p=f.Observe(121*day,122*day,0,1,new[]{new NativeDonorCorrection.Feature("A","A",1),new NativeDonorCorrection.Feature("B","B",-1)},null);
        if(!p.Ready||Math.Abs(p.Value-6)>.3||p.LatestMaturity>=121*day)
            throw new ArgumentException("JOINT_RIDGE_COMMON_BASE_TEST");
        var same=new NativeJointResidualRidge(Array.Empty<string>(),30,.05);
        for(int i=1;i<=24;i++)same.Observe(i*day,i*day+1,0,0,Array.Empty<NativeDonorCorrection.Feature>(),1);
        var q=same.Observe(25*day,26*day,0,0,Array.Empty<NativeDonorCorrection.Feature>(),999);
        var next=same.Observe(26*day,27*day,0,0,Array.Empty<NativeDonorCorrection.Feature>(),null);
        if(!q.Ready||Math.Abs(q.Value-next.Value)>1e-8||next.LatestMaturity>=26*day)
            throw new ArgumentException("JOINT_RIDGE_STRICT_RELEASE_TEST");
        var gap=new NativeJointResidualRidge(Array.Empty<string>(),7,.05);
        var noFeatures=Array.Empty<NativeDonorCorrection.Feature>();
        for(int i=1;i<=24;i++)gap.Observe(i*day,i*day+1,0,0,noFeatures,1);
        var early=gap.Observe(25*day,25*day,0,0,noFeatures,null);
        var late=gap.Observe(38*day+1,38*day+1,0,0,noFeatures,null);
        double initial=Enumerable.Range(0,24).Sum(i=>Math.Pow(.5,i/7d));
        if(!early.Ready||late.Ready||late.Value!=0||late.LatestMaturity!=24*day+1||
            Math.Abs(late.DecisionMass-initial/4)>1e-8||
            Math.Abs(early.EffectiveSampleSize-late.EffectiveSampleSize)>1e-8)
            throw new ArgumentException("JOINT_RIDGE_DECISION_MASS_TEST");
        // Fit just before support expires in the same day. Releasing a label
        // exactly at the previous decision remains causal, not a backwards clock.
        var intra=new NativeJointResidualRidge(Array.Empty<string>(),7,.05);
        for(int i=1;i<=24;i++)intra.Observe(i*day,i*day+1,0,0,noFeatures,1);
        long morning=32*day;
        var before=intra.Observe(morning,morning,0,0,noFeatures,100);
        var after=intra.Observe(morning+day-1,morning+day-1,0,0,noFeatures,null);
        if(!before.Ready||after.Ready||after.Value!=0||after.LatestMaturity!=before.LatestMaturity||
            after.DecisionMass<=after.SnapshotMassAtDecision)
            throw new ArgumentException("JOINT_RIDGE_INTRADAY_SNAPSHOT_TEST");
    }
}
