using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

public sealed record NativeComponentCorrection(decimal Gross,decimal Debit,decimal NetStandardError)
{
    public decimal Net=>Gross-Debit;
    public decimal LowerNet=>Net-NetStandardError;
}
public sealed record NativeRegimeComponentFeedback(string Identity,long Origin,long DecisionAt,long AvailableAt,
    decimal GrossError,decimal NetError,NativeComponentCorrection? PriorFull,NativeComponentCorrection? PriorRegime);
public sealed record NativeRegimeComponentFit(long LatestAvailableAt,int Origins,int Days,int ValidationDays,
    long? CandidateChangeDay,decimal ChangeStrength,decimal EffectiveRegimeDays,
    NativeComponentCorrection Full,NativeComponentCorrection Regime,string SelectedExpert,
    decimal BaselineLoss,decimal FullLoss,decimal RegimeLoss)
{
    public NativeComponentCorrection Applied=>SelectedExpert=="REGIME"?Regime:SelectedExpert=="FULL"?Full:new(0m,0m,0m);
    public bool RegimeChangeProven=>false;
}
// All money is conditional intention error per supported margin EUR. Both
// channels have the same unit: signed debit error = gross error - net error.
// A candidate change point is estimated on matured origin-day means; older
// days retain strictly positive weights. A baseline/full/regime contest is
// scored only with predictions issued before the actual label matured.
// No fixed trailing observation window, no change to execution charges.
public sealed class NativeRegimeComponentLearning
{
    sealed class Origin
    {
        public int Count,Validation;
        public decimal Gross,Debit,BaseLoss,FullLoss,RegimeLoss;
    }
    readonly Dictionary<long,Origin> origins=new();
    readonly HashSet<string> identities=new(StringComparer.Ordinal);
    long latest;
    NativeRegimeComponentFit? cached;bool dirty=true;
    public void Observe(NativeRegimeComponentFeedback f,long asOf)
    {
        if(string.IsNullOrWhiteSpace(f.Identity)||f.Origin<=0||f.DecisionAt<=f.Origin||
            f.AvailableAt<=f.DecisionAt||f.AvailableAt>=asOf||
            (f.PriorFull is null)!=(f.PriorRegime is null))
            throw new ArgumentException("REGIME_COMPONENT_FEEDBACK_CLOCK");
        if(!identities.Add(f.Identity))throw new ArgumentException("REGIME_COMPONENT_DUPLICATE");
        if(!origins.TryGetValue(f.Origin,out var o))origins.Add(f.Origin,o=new Origin());
        o.Count++;o.Gross+=f.GrossError;o.Debit+=f.GrossError-f.NetError;
        decimal Loss(decimal g,decimal n)=>(f.GrossError-g)*(f.GrossError-g)+(f.NetError-n)*(f.NetError-n);
        if(f.PriorFull is { } full&&f.PriorRegime is { } regime)
        {
            o.Validation++;o.BaseLoss+=Loss(0m,0m);o.FullLoss+=Loss(full.Gross,full.Net);o.RegimeLoss+=Loss(regime.Gross,regime.Net);
        }
        latest=Math.Max(latest,f.AvailableAt);dirty=true;
    }
    public NativeRegimeComponentFit? Estimate(long asOf)
    {
        if(latest>=asOf)throw new ArgumentException("REGIME_COMPONENT_PREFIX_CLOCK");
        if(!dirty)return cached;
        dirty=false;cached=null;
        var days=origins.OrderBy(x=>x.Key).GroupBy(x=>x.Key/86400000L).Select(g=>new{
            Day=g.Key,Gross=g.Average(x=>x.Value.Gross/x.Value.Count),Debit=g.Average(x=>x.Value.Debit/x.Value.Count),
            Validation=g.Where(x=>x.Value.Validation>0).Select(x=>x.Value).ToArray()}).ToArray();
        if(days.Length<2)return null;
        int n=days.Length;
        decimal gm=days.Average(d=>d.Gross),dm=days.Average(d=>d.Debit);
        decimal Sq(decimal x)=>x*x;
        decimal total=days.Sum(d=>Sq(d.Gross-gm)+Sq(d.Debit-dm));
        decimal pg=0m,pd=0m,best=0m;int split=0;
        // Exact full prefix candidate change scan, minimum 2 distinct days
        // on both sides only to avoid a single-day change inference.
        for(int i=1;i<n;i++)
        {
            pg+=days[i-1].Gross;pd+=days[i-1].Debit;
            if(i<2||n-i<2)continue;
            decimal dg=pg/i-(gm*n-pg)/(n-i),dd=pd/i-(dm*n-pd)/(n-i);
            decimal explained=(decimal)i*(n-i)/n*(Sq(dg)+Sq(dd));
            if(explained>best){best=explained;split=i;}
        }
        decimal strength=total>0m?Math.Clamp(best/total,0m,1m):0m;
        decimal[] weights=Enumerable.Range(0,n).Select(i=>split==0||i>=split?1m:
            1m/(1m+strength*(days[split].Day-days[i].Day)/Math.Max(1L,days[n-1].Day-days[split].Day+1L))).ToArray();
        NativeComponentCorrection Predict(decimal[] w)
        {
            decimal mass=w.Sum(),ess=mass*mass/w.Sum(Sq);
            decimal g=days.Select((d,i)=>d.Gross*w[i]).Sum()/mass,d=days.Select((v,i)=>v.Debit*w[i]).Sum()/mass;
            decimal variance=days.Select((v,i)=>w[i]*Sq(v.Gross-v.Debit-g+d)).Sum()/mass;
            decimal se=ess>1m?(decimal)Math.Sqrt((double)(variance/(ess-1m))):0m;
            return new(g,d,se);
        }
        var full=Predict(Enumerable.Repeat(1m,n).ToArray());var regime=Predict(weights);
        // Same matched validation population and current as-of relevance for
        // all experts. A tie preserves the less complex prior/baseline.
        decimal massV=0m,b=0m,f=0m,r=0m;int nv=0;
        for(int i=0;i<n;i++)
        {
            var v=days[i].Validation;if(v.Length==0)continue;
            nv++;massV+=weights[i];b+=weights[i]*v.Average(o=>o.BaseLoss/o.Validation);
            f+=weights[i]*v.Average(o=>o.FullLoss/o.Validation);r+=weights[i]*v.Average(o=>o.RegimeLoss/o.Validation);
        }
        if(massV>0m){b/=massV;f/=massV;r/=massV;}
        string selected=nv<2?"BASELINE":f<b&&f<=r?"FULL":r<b&&r<f?"REGIME":"BASELINE";
        return cached=new(latest,origins.Count,n,nv,split>0?days[split].Day*86400000L:null,strength,
            weights.Sum()*weights.Sum()/weights.Sum(Sq),full,regime,selected,b,f,r);
    }
}
