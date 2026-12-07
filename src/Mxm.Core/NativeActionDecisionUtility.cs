using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// These rows describe an individual intention under an explicit execution recipe.
// A supported geometry refusal costs no execution cash; unknown entry/exit support
// is never silently relabeled as a zero-return refusal or a guaranteed HOLD.
public sealed record NativeActionUtilityFeedback(string ActionIdentity,string TargetKey,long Origin,
    long AvailableAt,decimal ForecastNet,decimal? ActualNet,bool Executed,bool SupportedRefusal,
    bool CompleteProtection,bool CompleteFunding)
{
    public decimal? OccupiedMarginEurHours {get;init;}
    public bool MatureAt(long at)=>Origin>0&&Origin<AvailableAt&&AvailableAt<at&&
        !string.IsNullOrWhiteSpace(ActionIdentity)&&!string.IsNullOrWhiteSpace(TargetKey)&&
        (Executed&&!SupportedRefusal&&CompleteProtection&&CompleteFunding&&ActualNet.HasValue||
         !Executed&&SupportedRefusal&&ActualNet==0m);
}
public sealed record NativeActionUtilityEstimate(string TargetKey,long At,int Intentions,int Days,
    int Executed,int Refused,long LatestAvailableAt,decimal FillProbability,decimal ConditionalBias,
    decimal ConditionalExpectedNet,decimal IntentionExpectedNet,decimal? PositiveProbability,
    decimal? MeanGain,decimal? MeanLoss,decimal? WorstObservedLoss,
    decimal? DayResidualStandardError,bool IsCertifiedStatisticalBound=false,decimal? ExpectedOccupiedMarginEurHours=null);

public static class NativeActionDecisionUtility
{
    public static NativeActionUtilityEstimate? Estimate(IEnumerable<NativeActionUtilityFeedback> prefix,
        string targetKey,long at,decimal currentConditionalNet,int minimumOrigins=24,int minimumDays=5)
    {
        if(minimumOrigins<2||minimumDays<2)throw new ArgumentException("UTILITY_SUPPORT_MINIMA");
        var rows=prefix.Where(x=>x.TargetKey==targetKey&&x.MatureAt(at)&&
            (x.ForecastNet>0m)==(currentConditionalNet>0m))
            .OrderBy(x=>x.Origin).ThenBy(x=>x.ActionIdentity,StringComparer.Ordinal).ToArray();
        // Duplicates are a domain error, never extra statistical support.
        if(rows.GroupBy(x=>x.ActionIdentity,StringComparer.Ordinal).Any(g=>g.Count()!=1))
            throw new ArgumentException("UTILITY_DUPLICATE_ACTION_IDENTITY");
        rows=rows.TakeLast(168).ToArray();
        var days=rows.GroupBy(x=>x.AvailableAt/86_400_000L).ToArray();
        if(rows.Length<minimumOrigins||days.Length<minimumDays)return null;
        decimal total=days.Length;
        var dayCounts=days.ToDictionary(g=>g.Key,g=>g.Count());
        decimal Weight(NativeActionUtilityFeedback r)=>1m/dayCounts[r.AvailableAt/86_400_000L];
        var fills=rows.Where(x=>x.Executed).ToArray();
        decimal filled=fills.Sum(Weight),p=filled/total;
        decimal bias=filled==0m?0m:fills.Sum(x=>Weight(x)*(x.ActualNet!.Value-x.ForecastNet))/filled;
        decimal conditional=currentConditionalNet+bias;
        decimal? Prob()=>filled==0m?null:fills.Sum(x=>Weight(x)*(x.ActualNet>0m?1m:0m))/filled;
        decimal? Part(bool positive)=>filled==0m?null:fills.Sum(x=>Weight(x)*(positive?Math.Max(0m,x.ActualNet!.Value):Math.Max(0m,-x.ActualNet!.Value)))/filled;
        var residualDays=fills.GroupBy(x=>x.AvailableAt/86_400_000L).Select(g=>g.Average(x=>x.ActualNet!.Value-x.ForecastNet)).ToArray();
        decimal? se=residualDays.Length<2?null:(decimal)Math.Sqrt((double)(residualDays.Sum(x=>(x-residualDays.Average())*(x-residualDays.Average()))/
            (residualDays.Length*(residualDays.Length-1m))));
        return new(targetKey,at,rows.Length,days.Length,fills.Length,rows.Length-fills.Length,rows.Max(x=>x.AvailableAt),
            p,bias,conditional,p*conditional,Prob(),Part(true),Part(false),
            fills.Length==0?null:Math.Max(0m,-fills.Min(x=>x.ActualNet!.Value)),se,false,
            rows.All(x=>x.OccupiedMarginEurHours is >=0m)?rows.Sum(x=>Weight(x)*x.OccupiedMarginEurHours!.Value)/total:null);
    }
}
