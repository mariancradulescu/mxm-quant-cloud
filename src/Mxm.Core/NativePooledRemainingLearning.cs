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

// Pool only exact recipe/source/volume strata, never different hypothetical
// volume or cost models. Multiple held geometries at one closed-bar origin
// divide that origin's mass; repeated states must be deduplicated beforehand.
public static class NativePooledRemainingLearning
{
    static bool Valid(NativePooledRemainingState s)=>!string.IsNullOrWhiteSpace(s.SourceIdentity)&&
        !string.IsNullOrWhiteSpace(s.State.Identity)&&!string.IsNullOrWhiteSpace(s.State.ComparisonKey)&&
        s.State.Origin>0&&s.State.DecisionAt>s.State.Origin&&s.State.OriginalUnits>0m&&
        s.State.AlternativeResidualUnits>0m&&s.State.AlternativeResidualUnits<=s.State.OriginalUnits&&
        s.State.GeometryContext.Length==3;
    public static NativePooledRemainingEstimate? Estimate(IEnumerable<NativePooledRemainingFeedback> prefix,
        NativePooledRemainingState current,NativeEconomicActionInformation info,
        int minimumOrigins=24,int minimumDays=5,int? maximumOrigins=null)
    {
        if(minimumOrigins<2||minimumDays<2||maximumOrigins is int limit&&limit<minimumOrigins)
            throw new ArgumentException("POOLED_REMAINING_SUPPORT_MINIMA");
        var c=current.State;
        if(!Valid(current)||!NativeEconomicActionInformationWeights.Supports(c.MarketContext,info))return null;
        var eligible=prefix.Where(r=>Valid(r.State)&&r.State.SourceIdentity==current.SourceIdentity&&
            r.State.State.ComparisonKey==c.ComparisonKey&&r.State.State.OriginalUnits==c.OriginalUnits&&
            r.State.State.AlternativeResidualUnits==c.AlternativeResidualUnits&&r.State.State.Origin<c.Origin&&
            r.State.State.DecisionAt<r.AvailableAt&&r.AvailableAt<c.DecisionAt)
            .OrderBy(x=>x.State.State.Origin).ThenBy(x=>x.State.State.Identity,StringComparer.Ordinal).ToArray();
        if(eligible.Select(x=>x.State.State.Identity).Distinct(StringComparer.Ordinal).Count()!=eligible.Length)
            throw new ArgumentException("POOLED_REMAINING_DUPLICATE_STATE");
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
                d+=(decimal)Math.Abs(Math.Atan((double)x.State.State.GeometryContext[i])-Math.Atan((double)c.GeometryContext[i]));
            return 1m/(1m+d/3m);
        }
        var support=days.SelectMany(day=>day.SelectMany(origin=>origin.Select(x=>
            (Row:x,Base:1m/day.Count()/origin.Count())))).ToArray();
        NativePooledRemainingMoment Moment(int mode)
        {
            var weighted=support.Select(x=>(x.Row,W:x.Base*(mode==0?1m:Geometry(x.Row))*
                (mode==2?NativeEconomicActionInformationWeights.Affinity(x.Row.State.State.MarketContext,c.MarketContext,info)!.Value:1m))).ToArray();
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
                x.Row.State.State.Origin,x.Row.AvailableAt,x.W,x.Row.Advantage)),c.DecisionAt)};
        }
        return new(current.SourceIdentity,c.ComparisonKey,c.DecisionAt,info.ToString(),rows.Length,origins.Length,days.Length,
            rows.Max(x=>x.AvailableAt),Moment(0),Moment(1),Moment(2));
    }
}
