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
    decimal? DayResidualStandardError,bool IsCertifiedStatisticalBound=false,decimal? ExpectedOccupiedMarginEurHours=null)
{
    public int? DistinctIntentionOrigins {get;init;}
    public int? DistinctExecutedOrigins {get;init;}
    public int? ExecutedMaturityDays {get;init;}
    public decimal? ExecutedEffectiveSampleSize {get;init;}
    public bool? ConditionalSupportMeetsRequestedMinima {get;init;}
    public decimal? NegativeProbability {get;init;}
    public decimal? ZeroProbability {get;init;}
    public decimal? MeanGainGivenWin {get;init;}
    public decimal? MeanLossGivenLoss {get;init;}
    public decimal? ObservedConditionalExpectancy {get;init;}
    public decimal? ObservedNetProfitFactor {get;init;}
}
public sealed record NativeActionFillSupport(string TargetKey,long At,int Intentions,int DistinctOrigins,
    int Days,int Executed,int Refused,long LatestAvailableAt,decimal FillProbability,
    decimal? ExpectedOccupiedMarginEurHours);

public static class NativeActionDecisionUtility
{
    static NativeActionUtilityFeedback[] ComparableRows(IEnumerable<NativeActionUtilityFeedback> prefix,
        string targetKey,long at,decimal currentConditionalNet)
    {
        var rows=prefix.Where(x=>x.TargetKey==targetKey&&x.MatureAt(at)&&
            (x.ForecastNet>0m)==(currentConditionalNet>0m))
            .OrderBy(x=>x.Origin).ThenBy(x=>x.ActionIdentity,StringComparer.Ordinal).ToArray();
        // Duplicates are a domain error, never extra statistical support.
        if(rows.GroupBy(x=>x.ActionIdentity,StringComparer.Ordinal).Any(g=>g.Count()!=1))
            throw new ArgumentException("UTILITY_DUPLICATE_ACTION_IDENTITY");
        return rows.TakeLast(168).ToArray();
    }
    static NativeActionFillSupport? FillSupport(NativeActionUtilityFeedback[] rows,string targetKey,long at,
        int minimumOrigins,int minimumDays)
    {
        if(minimumOrigins<2||minimumDays<2)throw new ArgumentException("UTILITY_SUPPORT_MINIMA");
        var days=rows.GroupBy(x=>x.AvailableAt/86_400_000L).ToArray();
        int origins=rows.Select(x=>x.Origin).Distinct().Count();
        if(origins<minimumOrigins||days.Length<minimumDays)return null;
        return new(targetKey,at,rows.Length,origins,days.Length,rows.Count(x=>x.Executed),
            rows.Count(x=>!x.Executed),rows.Max(x=>x.AvailableAt),
            days.Average(g=>g.Count(x=>x.Executed)/(decimal)g.Count()),
            rows.All(x=>x.OccupiedMarginEurHours is >=0m)?days.Average(g=>g.Average(x=>x.OccupiedMarginEurHours!.Value)):null);
    }
    // A mature refusal is evidence about modeled execution, not a monetary
    // outcome conditional on execution. Expose that probability independently.
    public static NativeActionFillSupport? EstimateFillProbability(IEnumerable<NativeActionUtilityFeedback> prefix,
        string targetKey,long at,decimal currentConditionalNet,int minimumOrigins=24,int minimumDays=5)
        =>FillSupport(ComparableRows(prefix,targetKey,at,currentConditionalNet),targetKey,at,minimumOrigins,minimumDays);

    public static NativeActionUtilityEstimate? Estimate(IEnumerable<NativeActionUtilityFeedback> prefix,
        string targetKey,long at,decimal currentConditionalNet,int minimumOrigins=24,int minimumDays=5)
    {
        var rows=ComparableRows(prefix,targetKey,at,currentConditionalNet);
        var fillSupport=FillSupport(rows,targetKey,at,minimumOrigins,minimumDays);
        if(fillSupport is null||fillSupport.Executed==0)return null;
        var days=rows.GroupBy(x=>x.AvailableAt/86_400_000L).ToArray();
        decimal total=days.Length;
        var dayCounts=days.ToDictionary(g=>g.Key,g=>g.Count());
        decimal Weight(NativeActionUtilityFeedback r)=>1m/dayCounts[r.AvailableAt/86_400_000L];
        var fills=rows.Where(x=>x.Executed).ToArray();
        decimal filled=fills.Sum(Weight),p=filled/total;
        decimal bias=fills.Sum(x=>Weight(x)*(x.ActualNet!.Value-x.ForecastNet))/filled;
        decimal conditional=currentConditionalNet+bias;
        decimal? Prob()=>filled==0m?null:fills.Sum(x=>Weight(x)*(x.ActualNet>0m?1m:0m))/filled;
        decimal? Part(bool positive)=>filled==0m?null:fills.Sum(x=>Weight(x)*(positive?Math.Max(0m,x.ActualNet!.Value):Math.Max(0m,-x.ActualNet!.Value)))/filled;
        var residualDays=fills.GroupBy(x=>x.AvailableAt/86_400_000L).Select(g=>g.Average(x=>x.ActualNet!.Value-x.ForecastNet)).ToArray();
        decimal? se=residualDays.Length<2?null:(decimal)Math.Sqrt((double)(residualDays.Sum(x=>(x-residualDays.Average())*(x-residualDays.Average()))/
            (residualDays.Length*(residualDays.Length-1m))));
        decimal winWeight=fills.Where(x=>x.ActualNet>0m).Sum(Weight),lossWeight=fills.Where(x=>x.ActualNet<0m).Sum(Weight);
        decimal positiveMoney=fills.Sum(x=>Weight(x)*Math.Max(0m,x.ActualNet!.Value));
        decimal negativeMoney=fills.Sum(x=>Weight(x)*Math.Max(0m,-x.ActualNet!.Value));
        int executedOrigins=fills.Select(x=>x.Origin).Distinct().Count();
        return new(targetKey,at,rows.Length,days.Length,fills.Length,rows.Length-fills.Length,rows.Max(x=>x.AvailableAt),
            p,bias,conditional,p*conditional,Prob(),Part(true),Part(false),
            Math.Max(0m,-fills.Min(x=>x.ActualNet!.Value)),se,false,
            rows.All(x=>x.OccupiedMarginEurHours is >=0m)?rows.Sum(x=>Weight(x)*x.OccupiedMarginEurHours!.Value)/total:null)
        {
            DistinctIntentionOrigins=fillSupport.DistinctOrigins,DistinctExecutedOrigins=executedOrigins,
            ExecutedMaturityDays=residualDays.Length,
            ExecutedEffectiveSampleSize=filled*filled/fills.Sum(x=>Weight(x)*Weight(x)),
            ConditionalSupportMeetsRequestedMinima=executedOrigins>=minimumOrigins&&residualDays.Length>=minimumDays,
            NegativeProbability=lossWeight/filled,ZeroProbability=(filled-winWeight-lossWeight)/filled,
            MeanGainGivenWin=winWeight>0m?positiveMoney/winWeight:null,
            MeanLossGivenLoss=lossWeight>0m?negativeMoney/lossWeight:null,
            ObservedConditionalExpectancy=(positiveMoney-negativeMoney)/filled,
            ObservedNetProfitFactor=negativeMoney>0m?positiveMoney/negativeMoney:null
        };
    }
}
