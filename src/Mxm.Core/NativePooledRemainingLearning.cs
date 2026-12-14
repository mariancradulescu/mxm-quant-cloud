using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

public sealed record NativePooledRemainingState(string SourceIdentity,NativeRemainingPairState State);
public sealed record NativePooledRemainingFeedback(NativePooledRemainingState State,long AvailableAt,
    decimal CloseNet,decimal AlternativeNet)
{
    public decimal Advantage=>AlternativeNet-CloseNet;
}
public sealed record NativePooledRemainingMoment(decimal CloseNet,decimal AlternativeNet,decimal Advantage,
    decimal ProbabilityPositiveAdvantage,decimal AdvantageQ10,decimal AdvantageQ50,decimal AdvantageQ90,
    decimal EffectiveOrigins,decimal EffectiveDays)
{
    public NativeDependenceSensitivityResult? Dependence {get;init;}
}
public sealed record NativePooledRemainingEstimate(string SourceIdentity,string Key,long DecisionAt,string Information,
    int Rows,int DistinctOrigins,int Days,long LatestAvailableAt,NativePooledRemainingMoment Prior,
    NativePooledRemainingMoment Geometry,NativePooledRemainingMoment Context)
{
    public bool ConditionalPortfolioProfitCertified=>false;
    public bool OpportunityCostPriced=>false;
}
public sealed record NativePooledRemainingPriorEstimate(string SourceIdentity,string Key,long DecisionAt,
    int Rows,int DistinctOrigins,int Days,long LatestAvailableAt,NativePooledRemainingMoment Prior)
{
    public bool MarketContextRequired=>false;
    public bool ConditionalPortfolioProfitCertified=>false;
    public bool OpportunityCostPriced=>false;
}

// Pool only exact recipe/source/volume strata, never different hypothetical
// volume or cost models. Multiple held geometries at one closed-bar origin
// divide that origin's mass; repeated states must be deduplicated beforehand.
public static class NativePooledRemainingLearning
{
    static bool Valid(NativePooledRemainingState s)=>!string.IsNullOrWhiteSpace(s.SourceIdentity)&&
        !string.IsNullOrWhiteSpace(s.State.Identity)&&!string.IsNullOrWhiteSpace(s.State.ComparisonKey)&&
        s.State.Origin>0&&s.State.DecisionAt>s.State.Origin&&s.State.OriginalUnits>0m&&
        s.State.AlternativeResidualUnits>0m&&s.State.AlternativeResidualUnits<=s.State.OriginalUnits&&
        s.State.GeometryContext is {Length:3};
    static NativePooledRemainingFeedback[] Eligible(IEnumerable<NativePooledRemainingFeedback> prefix,NativePooledRemainingState current)
    {
        var c=current.State;
        var rows=prefix.Where(r=>Valid(r.State)&&r.State.SourceIdentity==current.SourceIdentity&&
            r.State.State.ComparisonKey==c.ComparisonKey&&r.State.State.OriginalUnits==c.OriginalUnits&&
            r.State.State.AlternativeResidualUnits==c.AlternativeResidualUnits&&r.State.State.Origin<c.Origin&&
            r.State.State.DecisionAt<r.AvailableAt&&r.AvailableAt<c.DecisionAt)
            .OrderBy(x=>x.State.State.Origin).ThenBy(x=>x.State.State.Identity,StringComparer.Ordinal).ToArray();
        if(rows.Select(x=>x.State.State.Identity).Distinct(StringComparer.Ordinal).Count()!=rows.Length)
            throw new ArgumentException("POOLED_REMAINING_DUPLICATE_STATE");
        return rows;
    }
    static (NativePooledRemainingFeedback Row,decimal Base)[] BaseWeights(NativePooledRemainingFeedback[] rows)
        =>rows.GroupBy(x=>x.State.State.Origin).GroupBy(x=>x.Key/86400000L).SelectMany(day=>
            day.SelectMany(origin=>origin.Select(x=>(Row:x,Base:1m/day.Count()/origin.Count())))).ToArray();
    static NativePooledRemainingMoment Summarize((NativePooledRemainingFeedback Row,decimal W)[] weighted,long decisionAt)
    {
        decimal total=weighted.Sum(x=>x.W);
        decimal Mean(Func<NativePooledRemainingFeedback,decimal> f)=>weighted.Sum(x=>x.W*f(x.Row))/total;
        decimal Q(decimal q)
        {
            decimal mass=0m;
            foreach(var x in weighted.OrderBy(x=>x.Row.Advantage).ThenBy(x=>x.Row.State.State.Identity,StringComparer.Ordinal))
            {mass+=x.W;if(mass>=total*q)return x.Row.Advantage;}
            return weighted.Max(x=>x.Row.Advantage);
        }
        decimal ESS(IEnumerable<decimal> a)=>total*total/a.Sum(w=>w*w);
        return new(Mean(x=>x.CloseNet),Mean(x=>x.AlternativeNet),Mean(x=>x.Advantage),Mean(x=>x.Advantage>0m?1m:0m),
            Q(.1m),Q(.5m),Q(.9m),ESS(weighted.GroupBy(x=>x.Row.State.State.Origin).Select(g=>g.Sum(x=>x.W))),
            ESS(weighted.GroupBy(x=>x.Row.State.State.Origin/86400000L).Select(g=>g.Sum(x=>x.W))))
        {Dependence=NativeDependenceSensitivity.Assess(weighted.Select(x=>new NativeDependenceObservation(
            x.Row.State.State.Origin,x.Row.AvailableAt,x.W,x.Row.Advantage)),decisionAt)};
    }

    // A prior uses no market-context features. Preserve the old matched
    // context/geometry ablation below; missing features are never filled with zero.
    public static NativePooledRemainingPriorEstimate? EstimateUnconditionalPrior(IEnumerable<NativePooledRemainingFeedback> prefix,
        NativePooledRemainingState current,int minimumOrigins=24,int minimumDays=5,int? maximumOrigins=null)
    {
        if(minimumOrigins<2||minimumDays<2||maximumOrigins is int limit&&limit<minimumOrigins)
            throw new ArgumentException("POOLED_REMAINING_SUPPORT_MINIMA");
        if(!Valid(current))return null;
        var groups=Eligible(prefix,current).GroupBy(x=>x.State.State.Origin);
        var rows=(maximumOrigins is int bound?groups.TakeLast(bound):groups).SelectMany(x=>x).ToArray();
        int origins=rows.Select(x=>x.State.State.Origin).Distinct().Count(),
            days=rows.Select(x=>x.State.State.Origin/86400000L).Distinct().Count();
        if(origins<minimumOrigins||days<minimumDays)return null;
        var weights=BaseWeights(rows).Select(x=>(x.Row,W:x.Base)).ToArray();
        return new(current.SourceIdentity,current.State.ComparisonKey,current.State.DecisionAt,rows.Length,origins,days,
            rows.Max(x=>x.AvailableAt),Summarize(weights,current.State.DecisionAt));
    }
    // A caller can distinguish absent mature money support from a context gate.
    // These counts describe the exact supplied bank, never the full estate.
    public static NativePooledRemainingSupport Diagnose(IEnumerable<NativePooledRemainingFeedback> prefix,
        NativePooledRemainingState current,NativeEconomicActionInformation info,int minimumOrigins=24,int minimumDays=5)
    {
        if(minimumOrigins<2||minimumDays<2)throw new ArgumentException("POOLED_REMAINING_SUPPORT_MINIMA");
        var input=prefix.ToArray();var c=current.State;
        if(!Valid(current))return new("CURRENT_STATE_INVALID",input.Length,0,0,0,0,0,0,0,0,false);
        var source=input.Where(r=>Valid(r.State)&&r.State.SourceIdentity==current.SourceIdentity).ToArray();
        var recipe=source.Where(r=>r.State.State.ComparisonKey==c.ComparisonKey).ToArray();
        var volume=recipe.Where(r=>r.State.State.OriginalUnits==c.OriginalUnits&&
            r.State.State.AlternativeResidualUnits==c.AlternativeResidualUnits).ToArray();
        var mature=Eligible(volume,current);
        var compatible=mature.Where(r=>NativeEconomicActionInformationWeights.Supports(r.State.State.MarketContext,info)).ToArray();
        int origins=mature.Select(r=>r.State.State.Origin).Distinct().Count(),
            days=mature.Select(r=>r.State.State.Origin/86400000L).Distinct().Count(),
            co=compatible.Select(r=>r.State.State.Origin).Distinct().Count(),
            cd=compatible.Select(r=>r.State.State.Origin/86400000L).Distinct().Count();
        bool context=NativeEconomicActionInformationWeights.Supports(c.MarketContext,info);
        string reason=origins<minimumOrigins?"MATURE_MONEY_ORIGINS_INSUFFICIENT":days<minimumDays?"MATURE_MONEY_DAYS_INSUFFICIENT":
            !context?"CURRENT_CONTEXT_UNAVAILABLE":co<minimumOrigins?"CONTEXT_COMPATIBLE_ORIGINS_INSUFFICIENT":
            cd<minimumDays?"CONTEXT_COMPATIBLE_DAYS_INSUFFICIENT":"SUPPORTED";
        return new(reason,input.Length,source.Length,recipe.Length,volume.Length,mature.Length,origins,days,
            compatible.Length,co,context){ContextDays=cd};
    }
    // Same exact money/source/volume support as the unconditional prior, with
    // geometry weighting only. No market feature is filled or required.
    public static NativePooledRemainingPriorEstimate? EstimateGeometry(IEnumerable<NativePooledRemainingFeedback> prefix,
        NativePooledRemainingState current,int minimumOrigins=24,int minimumDays=5)
    {
        if(minimumOrigins<2||minimumDays<2)throw new ArgumentException("POOLED_REMAINING_SUPPORT_MINIMA");
        if(!Valid(current))return null;
        var rows=Eligible(prefix,current);
        int origins=rows.Select(r=>r.State.State.Origin).Distinct().Count(),days=rows.Select(r=>r.State.State.Origin/86400000L).Distinct().Count();
        if(origins<minimumOrigins||days<minimumDays)return null;
        decimal Kernel(NativePooledRemainingFeedback x)
        {
            decimal distance=0m;for(int i=0;i<3;i++)
                distance+=(decimal)Math.Abs(Math.Atan((double)x.State.State.GeometryContext[i])-Math.Atan((double)current.State.GeometryContext[i]));
            return 1m/(1m+distance/3m);
        }
        var weights=BaseWeights(rows).Select(x=>(x.Row,W:x.Base*Kernel(x.Row))).ToArray();
        return new(current.SourceIdentity,current.State.ComparisonKey,current.State.DecisionAt,rows.Length,origins,days,
            rows.Max(x=>x.AvailableAt),Summarize(weights,current.State.DecisionAt));
    }
    public static NativePooledRemainingEstimate? Estimate(IEnumerable<NativePooledRemainingFeedback> prefix,
        NativePooledRemainingState current,NativeEconomicActionInformation info,
        int minimumOrigins=24,int minimumDays=5,int? maximumOrigins=null)
    {
        if(minimumOrigins<2||minimumDays<2||maximumOrigins is int limit&&limit<minimumOrigins)
            throw new ArgumentException("POOLED_REMAINING_SUPPORT_MINIMA");
        var c=current.State;
        if(!Valid(current)||c.GeometryContext is not {Length:3} currentGeometry||
            !NativeEconomicActionInformationWeights.Supports(c.MarketContext,info))return null;
        var eligible=Eligible(prefix,current);
        // Incompatible origins cannot consume the compatible-history budget.
        // Equal origin/day mass remains the unit of information, not row count.
        var compatible=eligible.Where(x=>NativeEconomicActionInformationWeights.Supports(x.State.State.MarketContext,info))
            .GroupBy(x=>x.State.State.Origin);
        var rows=(maximumOrigins is int bound?compatible.TakeLast(bound):compatible).SelectMany(x=>x).ToArray();
        var origins=rows.GroupBy(x=>x.State.State.Origin).ToArray();
        var days=origins.GroupBy(x=>x.Key/86400000L).ToArray();
        if(origins.Length<minimumOrigins||days.Length<minimumDays)return null;
        decimal Geometry(NativePooledRemainingFeedback x)
        {
            decimal d=0m;for(int i=0;i<3;i++)
                d+=(decimal)Math.Abs(Math.Atan((double)x.State.State.GeometryContext[i])-Math.Atan((double)currentGeometry[i]));
            return 1m/(1m+d/3m);
        }
        var support=BaseWeights(rows);
        NativePooledRemainingMoment Moment(int mode)
        {
            var weighted=support.Select(x=>(x.Row,W:x.Base*(mode==0?1m:Geometry(x.Row))*
                (mode==2?NativeEconomicActionInformationWeights.Affinity(x.Row.State.State.MarketContext,c.MarketContext,info)!.Value:1m))).ToArray();
            return Summarize(weighted,c.DecisionAt);
        }
        return new(current.SourceIdentity,c.ComparisonKey,c.DecisionAt,info.ToString(),rows.Length,origins.Length,days.Length,
            rows.Max(x=>x.AvailableAt),Moment(0),Moment(1),Moment(2));
    }
}

public sealed record NativePooledRemainingSupport(string Status,int InputRows,int SameSourceRows,int SameRecipeRows,
    int SameVolumeRows,int MatureRows,int MatureOrigins,int MatureDays,int ContextRows,int ContextOrigins,bool CurrentContextKnown)
{
    public int ContextDays {get;init;}
}
