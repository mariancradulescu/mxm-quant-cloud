namespace Mxm.Core;

// Marginal match weighting inside the *unchanged* centered estimator cohort.
// No retrospective winner-only subset, no extra transfer and no new costs.
// Each origin day and symbol starts with equal mass; context may change
// relative mass but effective day support is still enforced.
internal static class NativeSoftRegimePayoff
{
    internal static NativeEurPayoff? Estimate(NativeEurCalibrationOutcome[] pool,NativeEurDecisionContext context,
        decimal risk,decimal cost,int minimumDays,decimal penalty,string cohort,string mode)
    {
        if(context.RegimeTransition is not { } target)return null;
        if(mode is not ("FAST" or "ALL"))throw new ArgumentException("SOFT_REGIME_MODE");
        if(!pool.Any(x=>x.Context?.RegimeTransition is not null))return null;
        decimal Match(NativeEurCalibrationOutcome x)
        {
            if(x.Context?.RegimeTransition is not { } v)return 1m;
            decimal bonus=v.Fast==target.Fast?1m:0m;
            if(mode=="ALL")
            {
                if(v.Slow==target.Slow)bonus++;
                if(v.RangeShift==target.RangeShift)bonus++;
                if(v.RelativeImpulse is int peer&&target.RelativeImpulse==peer)bonus++;
            }
            return 1m+bonus;
        }
        var daily=pool.GroupBy(x=>x.ClosedAt/86_400_000L).Select(day=>
        {
            var symbols=day.GroupBy(x=>x.Context!.Symbol).Select(symbol=>
            {
                var rows=symbol.Select(x=>(Episode:x,Weight:Match(x))).ToArray();
                decimal n=rows.Length;
                return (Mass:rows.Sum(x=>x.Weight)/n,
                    Gross:rows.Sum(x=>x.Weight*x.Episode.GrossEur/x.Episode.RiskEur*risk)/n,
                    Net:rows.Sum(x=>x.Weight*x.Episode.NetEur/x.Episode.RiskEur*risk)/n,
                    Positive:rows.Sum(x=>x.Weight*(x.Episode.NetEur>0m?1m:0m))/n);
            }).ToArray();
            decimal mass=symbols.Average(x=>x.Mass);
            return (Mass:mass,Gross:symbols.Average(x=>x.Gross)/mass,
                Net:symbols.Average(x=>x.Net)/mass,Positive:symbols.Average(x=>x.Positive)/mass);
        }).ToArray();
        if(daily.Length<minimumDays)return null;
        decimal sum=daily.Sum(x=>x.Mass),effective=sum*sum/daily.Sum(x=>x.Mass*x.Mass);
        if(effective<minimumDays||effective<=1m)return null;
        decimal Mean(Func<(decimal Mass,decimal Gross,decimal Net,decimal Positive),decimal> f)
            =>daily.Sum(x=>x.Mass*f(x))/sum;
        decimal gross=Mean(x=>x.Gross),net=Mean(x=>x.Net);
        decimal Lower(decimal mean,Func<(decimal Mass,decimal Gross,decimal Net,decimal Positive),decimal> f)
        {
            decimal variance=Mean(x=>(f(x)-mean)*(f(x)-mean))*effective/(effective-1m);
            return mean-penalty*(decimal)Math.Sqrt((double)(variance/effective));
        }
        decimal gl=Lower(gross,x=>x.Gross),nl=Lower(net,x=>x.Net);
        return new(pool.Length,daily.Length,gross,gl,Math.Min(net,gross-cost),Math.Min(nl,gl-cost),
            Mean(x=>x.Positive),pool.Min(x=>x.NetEur/x.RiskEur)*risk,pool.Max(x=>x.NetEur/x.RiskEur)*risk)
            {Cohort="CENTERED_"+cohort+"/SOFT_REGIME:"+mode,EffectiveObservationDays=effective,
             LatestEligibleObservationAt=pool.Max(x=>x.AvailableAt)};
    }
}
