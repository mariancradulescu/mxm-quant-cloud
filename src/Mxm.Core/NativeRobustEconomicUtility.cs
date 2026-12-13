namespace Mxm.Core;
internal sealed record NativeEconomicUtility(decimal MeanEur,decimal LowerMeanEur,decimal DownsideEur,
    decimal PositiveProbability,double ExpectedLog,double LowerExpectedLog,int Days,int Origins);
internal static class NativeRobustEconomicUtility
{
    // Research estimator: all statistics target the same supplied probability mass.
    // HAC uses day-level ratio-estimator influences, not unweighted daily means
    // around a differently weighted target. 1.645 and lag 7 remain research
    // heuristics; neither is a certified bound under small samples or selection.
    // Decimal money; floating-point log and HAC are not cash or execution authority.
    internal static NativeEconomicUtility Evaluate(decimal[] net,decimal[] weights,long[] days,decimal equity,bool calendarDistances=false)
    {
        if(net.Length==0||net.Length!=weights.Length||net.Length!=days.Length||equity<=0||
            weights.Any(x=>x<=0))throw new ArgumentException("ROBUST_UTILITY_OPERANDS");
        decimal mass=weights.Sum();decimal mean=net.Select((x,i)=>x*weights[i]).Sum()/mass;
        var ordered=Enumerable.Range(0,net.Length).OrderBy(i=>net[i]).ToArray();
        decimal acc=0,down=net[ordered[^1]];
        foreach(int i in ordered){acc+=weights[i];if(acc>=mass*.1m){down=net[i];break;}}
        var groups=Enumerable.Range(0,net.Length).GroupBy(i=>days[i]).OrderBy(g=>g.Key).ToArray();
        var calendarIndex=calendarDistances?groups.Select((g,i)=>(Day:g.Key,Index:i)).ToDictionary(x=>x.Day,x=>x.Index):null;
        var dayMass=groups.Select(g=>g.Sum(i=>weights[i])).ToArray();
        // For theta = sum(w*y)/sum(w), day influence is n*W_d/W*(y_d-theta).
        // This reduces to the former daily estimator for equal day masses.
        double[] monetaryInfluence=groups.Select((g,d)=>
            groups.Length*(double)(dayMass[d]/mass)*
            (double)(g.Sum(i=>net[i]*weights[i])/dayMass[d]-mean)).ToArray();
        bool bankrupt=net.Any(x=>x<=-equity);
        // Compute log wealth without rounding a solvent loss to -100% or a
        // small positive return to zero in binary floating-point subtraction.
        double LogGrowth(decimal value)
        {
            if(value< -equity/2m)
                return Math.Log((double)(equity+value)/(double)equity);
            double ratio=(double)value/(double)equity;
            double wealth=1d+ratio;
            return wealth==1d?ratio:Math.Log(wealth)*(ratio/(wealth-1d));
        }
        var dailyLogs=bankrupt?null:groups.Select((g,d)=>
            g.Sum(i=>(double)(weights[i]/dayMass[d])*LogGrowth(net[i]))).ToArray();
        double log=dailyLogs is null?double.NegativeInfinity:
            dailyLogs.Select((x,d)=>x*(double)(dayMass[d]/mass)).Sum();
        var logInfluence=dailyLogs?.Select((x,d)=>groups.Length*(double)(dayMass[d]/mass)*(x-log)).ToArray();
        double Se(double[] x)
        {
            double average=x.Average();int n=x.Length;
            if(n<2)return double.PositiveInfinity;
            double v=x.Sum(y=>(y-average)*(y-average))/n;
            int lag=calendarDistances?(int)Math.Min(7,groups[^1].Key-groups[0].Key):Math.Min(7,n-1);
            for(int k=1;k<=lag;k++)
            {
                double cov=0;
                if(calendarDistances)
                {
                    for(int j=0;j<n;j++)
                        if(calendarIndex!.TryGetValue(groups[j].Key-k,out int i))cov+=(x[j]-average)*(x[i]-average);
                }
                else for(int j=k;j<n;j++)cov+=(x[j]-average)*(x[j-k]-average);
                v+=2d*(1d-k/(lag+1d))*cov/n;
            }
            return Math.Sqrt(Math.Max(0d,v)/n);
        }
        double monetarySe=Se(monetaryInfluence);
        decimal lower=double.IsFinite(monetarySe)?mean-(decimal)(1.645d*monetarySe):decimal.MinValue;
        return new(mean,lower,down,net.Select((x,i)=>x>0?weights[i]:0m).Sum()/mass,log,
            logInfluence is null?double.NegativeInfinity:log-1.645d*Se(logInfluence),groups.Length,net.Length);
    }
}
