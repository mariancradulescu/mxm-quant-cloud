namespace Mxm.Core;

// No file, network, OS state, cTrader host, or previous model required.
// Features are formed at decision time from matured regional facts.
// Historical outcomes enter fitting only strictly after their observed exit.
public sealed record NativeRegionalAdaptiveRow(string Route,string Symbol,long At,long AvailableAt,
    decimal Impulse,decimal Dispersion,decimal TargetScale,decimal? OutcomeBps,decimal CostBps);
public sealed record NativeRegionalAdaptiveForecast(decimal MeanBps,decimal PositiveProbability,
    decimal ResidualMaeBps,int Days,long LatestMaturity);
public static class NativeRegionalAdaptiveFit
{
    const long Day=86_400_000;
    // Small deterministic ridge. Each origin day has total weight one.
    // Mode 0: local intercept; 1: regional impulse; 2: impulse + peer disagreement.
    public static NativeRegionalAdaptiveForecast? Predict(IEnumerable<NativeRegionalAdaptiveRow> history,
        NativeRegionalAdaptiveRow target,int lookbackDays,int mode)
    {
        if(target.At<=0||target.TargetScale<=0||lookbackDays<0||mode<0||mode>2)throw new ArgumentException("REGIONAL_ADAPTIVE_QUERY");
        long low=lookbackDays==0?0:target.At-lookbackDays*Day;
        var rows=history.Where(x=>x.Route==target.Route&&x.Symbol==target.Symbol&&
            x.At>=low&&x.At<x.AvailableAt&&x.AvailableAt<target.At&&x.OutcomeBps.HasValue&&x.TargetScale>0)
            .GroupBy(x=>x.At/Day).OrderBy(g=>g.Key).ToArray();
        if(rows.Length<8)return null;
        if(rows.SelectMany(g=>g).GroupBy(x=>x.At).Any(g=>g.Count()!=1))throw new ArgumentException("REGIONAL_ADAPTIVE_DUPLICATE");
        int n=mode==0?1:mode==1?2:4;
        decimal Clip(decimal x)=>Math.Max(-4m,Math.Min(4m,x));
        decimal[] X(NativeRegionalAdaptiveRow x)=>new[]{1m,Clip(x.Impulse),Clip(x.Dispersion),Clip(x.Impulse)*Clip(x.Dispersion)};
        var a=new decimal[n,n+1];
        foreach(var g in rows)foreach(var row in g)
        {
            decimal w=1m/g.Count(),y=row.OutcomeBps!.Value/row.TargetScale;
            var x=X(row);
            for(int i=0;i<n;i++){for(int j=0;j<n;j++)a[i,j]+=w*x[i]*x[j];a[i,n]+=w*x[i]*y;}
        }
        for(int i=1;i<n;i++)a[i,i]+=1m;
        for(int k=0;k<n;k++)
        {
            int pivot=Enumerable.Range(k,n-k).OrderByDescending(i=>Math.Abs(a[i,k])).First();
            if(Math.Abs(a[pivot,k])<.000000000001m)return null;
            for(int j=k;j<=n;j++)(a[k,j],a[pivot,j])=(a[pivot,j],a[k,j]);
            decimal v=a[k,k];for(int j=k;j<=n;j++)a[k,j]/=v;
            for(int i=0;i<n;i++)if(i!=k){decimal z=a[i,k];for(int j=k;j<=n;j++)a[i,j]-=z*a[k,j];}
        }
        decimal Fit(NativeRegionalAdaptiveRow x){var v=X(x);return Enumerable.Range(0,n).Sum(i=>a[i,n]*v[i]);}
        // In-fit residual distribution is diagnostic, NOT calibrated out-of-sample uncertainty.
        decimal pred=Fit(target),positive=rows.Average(g=>g.Average(x=>pred+x.OutcomeBps!.Value/x.TargetScale-Fit(x)>0?1m:0m));
        decimal mae=rows.Average(g=>g.Average(x=>Math.Abs(x.OutcomeBps!.Value/x.TargetScale-Fit(x))));
        return new(pred*target.TargetScale,positive,mae*target.TargetScale,rows.Length,rows.SelectMany(g=>g).Max(x=>x.AvailableAt));
    }
}
