using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;

// Causal research hypothesis: price amplitude blended with separately matured
// funded lifecycle outcomes. No inferred outcomes for rejected trades.
internal static class NativeFundedTransitionCalibration
{
    internal static NativeEurPayoff Estimate(NativeEurPayoff proxy,IEnumerable<NativeEurCalibrationOutcome> history,
        string symbol,long at,decimal risk,decimal cost,int priorDays=3)
    {
        var rows=history.Where(x=>x.AvailableAt<at&&x.ClosedAt<=x.AvailableAt&&x.RiskEur>0m).ToArray();
        var tagged=proxy with {PriceProxyNetMeanEur=proxy.NetMeanEur,PriceProxyPositiveFraction=proxy.ObservedPositiveNetFraction};
        if(rows.Length==0||risk<=0m)return tagged with {Cohort="PAV1_PRICE_PROXY_COLD_START_NO_FUNDED_PROBABILITY"};
        var days=rows.GroupBy(x=>x.AvailableAt/86_400_000L).Select(g=>
        {
            var values=g.Select(x=>
            {
                decimal gross=x.GrossEur/x.RiskEur*risk;
                decimal net=Math.Min(x.NetEur/x.RiskEur*risk,gross-cost);
                return (Gross:gross,Net:net,Weight:(x.Context?.Symbol??x.ArchiveSymbol)==symbol?2m:1m);
            }).ToArray();
            decimal weight=values.Sum(x=>x.Weight);
            return (Gross:values.Sum(x=>x.Gross*x.Weight)/weight,Net:values.Sum(x=>x.Net*x.Weight)/weight,
                Positive:values.Sum(x=>x.Net>0m?x.Weight:0m)/weight,Worst:values.Min(x=>x.Net),Best:values.Max(x=>x.Net));
        }).ToArray();
        decimal gm=days.Average(x=>x.Gross),nm=days.Average(x=>x.Net);
        decimal Width(Func<(decimal Gross,decimal Net,decimal Positive,decimal Worst,decimal Best),decimal> selector,decimal mean)
            =>days.Length>1?(decimal)Math.Sqrt(days.Sum(x=>Math.Pow((double)(selector(x)-mean),2))/(days.Length*(days.Length-1d))):
                Math.Max(Math.Abs(mean),Math.Max(Math.Abs(days[0].Worst-nm),Math.Abs(days[0].Best-nm)));
        decimal prior=priorDays;
        decimal Blend(decimal price,decimal monetary)=>(price*prior+monetary*days.Length)/(prior+days.Length);
        decimal grossMean=Blend(proxy.GrossMeanEur,gm),netMean=Math.Min(Blend(proxy.NetMeanEur,nm),grossMean-cost);
        decimal grossLower=Math.Min(grossMean,Blend(proxy.GrossLowerEur,gm-Width(x=>x.Gross,gm)));
        decimal netLower=Math.Min(Math.Min(netMean,grossLower-cost),Blend(proxy.NetLowerEur,nm-Width(x=>x.Net,nm)));
        decimal probability=days.Average(x=>x.Positive);
        return tagged with {ReconciledEpisodes=rows.Length,ObservationDays=days.Length,GrossMeanEur=grossMean,
            GrossLowerEur=grossLower,NetMeanEur=netMean,NetLowerEur=netLower,ObservedPositiveNetFraction=probability,
            FundedOutcomePositiveFraction=probability,NetWorstEur=days.Min(x=>x.Worst),NetBestEur=days.Max(x=>x.Best),
            Cohort="PAV1_PRIOR_FUNDED_OUTCOMES_DAY_WEIGHTED_COST_FLOOR_NOT_INDEPENDENT"};
    }
}
