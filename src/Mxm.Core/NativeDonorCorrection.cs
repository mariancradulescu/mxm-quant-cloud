using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;

// Causal residual correction. Caller binds closed features to decision clocks.
// Fit each donor and its local control on identical donor-available support.
// Donor-specific supports are not claimed identical across donors.
internal sealed class NativeDonorCorrection
{
    internal sealed record Feature(string Key,string Group,double Value);
    internal sealed record Contribution(string Key,string Group,double Skill,int PairedScores,double Weight,double Correction);
    internal sealed record Prediction(double Local,double Adaptive,Contribution[] Selected,long LatestMaturity,int MatureRows,
        double? PositiveProbability,bool Ready);
    sealed class Fit(int n)
    {
        readonly double[,] xx=new double[n,n];
        readonly double[] xy=new double[n];
        readonly HashSet<long> days=new();
        public int Count{get;private set;}
        public bool Ready=>Count>=24&&days.Count>=5;
        public void Add(double[] x,double y,long at)
        {
            Count++;days.Add(at/86400000L);
            for(int i=0;i<n;i++){xy[i]+=x[i]*y;for(int j=0;j<n;j++)xx[i,j]+=x[i]*x[j];}
        }
        public double Predict(double[] x)
        {
            var a=new double[n,n+1];
            for(int i=0;i<n;i++){for(int j=0;j<n;j++)a[i,j]=xx[i,j]+(i==j?1d:0d);a[i,n]=xy[i];}
            for(int i=0;i<n;i++)
            {
                double d=a[i,i];if(!(d>0&&double.IsFinite(d)))throw new ArgumentException("DONOR_RIDGE_PIVOT");
                for(int j=i;j<=n;j++)a[i,j]/=d;
                for(int k=0;k<n;k++)if(k!=i){double f=a[k,i];for(int j=i;j<=n;j++)a[k,j]-=f*a[i,j];}
            }
            double result=Enumerable.Range(0,n).Sum(i=>x[i]*a[i,n]);
            if(!double.IsFinite(result))throw new ArgumentException("DONOR_RIDGE_FINITE");
            return result;
        }
    }
    sealed class Expert
    {
        readonly Fit local=new(2),augmented=new(3);
        double lossLocal,lossDonor,mass;
        long last;
        public int Scores{get;private set;}
        // Seven calendar day half-life is an experimental parameter.
        static double Decay(long elapsed)=>Math.Pow(.5,elapsed/(7d*86400000d));
        public double Skill(long decision)=>Scores>=24&&lossLocal>0&&mass*Decay(Math.Max(0,decision-last))>=4d?
            1d-lossDonor/lossLocal:0d;
        public (double Local,double Donor)? Predict(double own,double value)
            =>local.Ready&&augmented.Ready?(local.Predict(new[]{1d,own}),augmented.Predict(new[]{1d,own,value})):null;
        public void Mature(double own,double value,double residual,long at,(double Local,double Donor)? p)
        {
            if(p is {} f)
            {
                double d=last==0?0:Decay(at-last);
                lossLocal=lossLocal*d+Math.Pow(f.Local-residual,2);
                lossDonor=lossDonor*d+Math.Pow(f.Donor-residual,2);
                mass=mass*d+1d;last=at;Scores++;
            }
            local.Add(new[]{1d,own},residual,at);augmented.Add(new[]{1d,own,value},residual,at);
        }
    }
    sealed record Row(Feature Feature,(double Local,double Donor)? Forecast);
    sealed record Pending(double Own,double Residual,Row[] Rows,double? Error);
    readonly Fit local=new(2);
    readonly Dictionary<string,Expert> experts=new(StringComparer.Ordinal);
    readonly PriorityQueue<Pending,long> pending=new();
    readonly Queue<double> errors=new();
    long lastDecision,latest;
    public Prediction Observe(long decision,long maturity,double own,double baseline,Feature[] features,double? actual)
    {
        if(decision<=lastDecision||maturity<decision||!double.IsFinite(own)||!double.IsFinite(baseline)||
            features.Any(f=>!double.IsFinite(f.Value))||features.Select(f=>f.Key).Distinct(StringComparer.Ordinal).Count()!=features.Length)
            throw new ArgumentException("DONOR_CLOCK_OR_FEATURES");
        lastDecision=decision;
        while(pending.TryPeek(out var z,out long available)&&available<decision)
        {
            pending.Dequeue();latest=Math.Max(latest,available);
            local.Add(new[]{1d,z.Own},z.Residual,available);
            foreach(var r in z.Rows)experts[r.Feature.Key].Mature(z.Own,r.Feature.Value,z.Residual,available,r.Forecast);
            if(z.Error is double err){errors.Enqueue(err);if(errors.Count>168)errors.Dequeue();}
        }
        var rows=new List<Row>();
        var candidates=new List<(Feature F,double Skill,int Scores,double Correction)>();
        foreach(var f in features.OrderBy(f=>f.Key,StringComparer.Ordinal))
        {
            if(!experts.TryGetValue(f.Key,out var e)){e=new Expert();experts.Add(f.Key,e);}
            var p=e.Predict(own,f.Value);rows.Add(new(f,p));
            double skill=e.Skill(decision);
            if(p is {} paired&&skill>0)candidates.Add((f,skill,e.Scores,paired.Donor-paired.Local));
        }
        // One symbol per slot (current OR lag); fine local channels one group.
        var selected=candidates.OrderByDescending(c=>c.Skill).ThenBy(c=>c.F.Key,StringComparer.Ordinal)
            .GroupBy(c=>c.F.Group,StringComparer.Ordinal).Select(g=>g.First()).Take(4).ToArray();
        double total=selected.Sum(x=>x.Skill);
        var contrib=selected.Select(c=>new Contribution(c.F.Key,c.F.Group,c.Skill,c.Scores,c.Skill/total,c.Correction)).ToArray();
        double ownMean=baseline+(local.Ready?local.Predict(new[]{1d,own}):0d);
        double adaptive=ownMean+contrib.Sum(c=>c.Weight*c.Correction);
        double? probability=errors.Count>=24?errors.Count(e=>adaptive+e>0)/(double)errors.Count:null;
        if(actual is double y)
        {
            if(!double.IsFinite(y))throw new ArgumentException("DONOR_LABEL_FINITE");
            pending.Enqueue(new(own,y-baseline,rows.ToArray(),local.Ready?y-adaptive:null),maturity);
        }
        return new(ownMean,adaptive,contrib,latest,local.Count,probability,local.Ready);
    }
    internal static void SelfTest()
    {
        const long day=86400000L;
        var k=new NativeDonorCorrection();
        for(int i=1;i<=120;i++)
        {
            double v=i%2==0?1d:-1d;
            k.Observe(i*day,i*day+1,0,0,new[]{new Feature("X:0","X",v),new Feature("X:1","X",v)},-3*v);
        }
        var p=k.Observe(121*day,122*day,0,0,new[]{new Feature("X:0","X",1),new Feature("X:1","X",1)},null);
        if(!p.Ready||p.Selected.Length!=1||p.Adaptive>=0||p.LatestMaturity>=121*day)
            throw new ArgumentException("DONOR_INVERSE_OR_GROUP_SELF_TEST");
        var q=new NativeDonorCorrection();
        q.Observe(day,2*day,1,0,Array.Empty<Feature>(),9);
        if(q.Observe(2*day,3*day,1,0,Array.Empty<Feature>(),null).MatureRows!=0||
           q.Observe(2*day+1,3*day,1,0,Array.Empty<Feature>(),null).MatureRows!=1)
            throw new ArgumentException("DONOR_STRICT_MATURITY_SELF_TEST");
    }
}
