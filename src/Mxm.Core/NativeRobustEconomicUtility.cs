namespace Mxm.Core;
internal sealed record NativeEconomicUtility(decimal MeanEur,decimal LowerMeanEur,decimal DownsideEur,
    decimal PositiveProbability,double ExpectedLog,double LowerExpectedLog,int Days,int Origins);
internal static class NativeRobustEconomicUtility
{
    // Registered research estimator. Decimal money; floating-point log and HAC
    // are statistical objectives, never cash or execution authority.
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
        var daily=groups.Select(g=>g.Sum(i=>net[i]*weights[i])/g.Sum(i=>weights[i])).Select(x=>(double)x).ToArray();
        bool bankrupt=net.Any(x=>x<=-equity);
        var logs=bankrupt?null:groups.Select(g=>g.Sum(i=>(double)weights[i]*Math.Log(1d+(double)(net[i]/equity)))/
            (double)g.Sum(i=>weights[i])).ToArray();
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
        double monetarySe=Se(daily),log=logs?.Average()??double.NegativeInfinity;
        decimal lower=double.IsFinite(monetarySe)?mean-(decimal)(1.645d*monetarySe):decimal.MinValue;
        return new(mean,lower,down,net.Select((x,i)=>x>0?weights[i]:0m).Sum()/mass,log,
            logs is null?double.NegativeInfinity:log-1.645d*Se(logs),groups.Length,net.Length);
    }
}
