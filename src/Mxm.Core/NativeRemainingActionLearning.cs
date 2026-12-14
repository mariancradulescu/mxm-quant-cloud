using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

public sealed record NativeRemainingPairState(string Identity,string PositionIdentity,string ComparisonKey,
    long Origin,long DecisionAt,decimal OriginalUnits,decimal AlternativeResidualUnits,
    decimal[] GeometryContext,decimal?[] MarketContext);
public sealed record NativeRemainingPairFeedback(NativeRemainingPairState State,long AvailableAt,
    decimal CloseNet,decimal AlternativeNet)
{
    public decimal Advantage=>AlternativeNet-CloseNet;
    public static NativeRemainingPairFeedback? FromLabels(NativeRemainingPairState s,
        NativeObservedRemainingLabel close,NativeObservedRemainingLabel alternative)
    {
        bool Same(NativeObservedRemainingLabel x)=>x.PositionIdentity==s.PositionIdentity&&
            x.ComparisonKey==s.ComparisonKey&&x.Origin==s.Origin&&x.DecisionAt==s.DecisionAt&&
            x.ClosedUnits+x.ResidualUnits==s.OriginalUnits&&x.AvailableAt>s.DecisionAt;
        if(!Same(close)||!Same(alternative)||close.Action!="CLOSE"||close.ResidualUnits!=0m||
            alternative.ResidualUnits!=s.AlternativeResidualUnits||alternative.ResidualUnits<=0m||
            close.IncrementalNet is not decimal c||alternative.IncrementalNet is not decimal a)return null;
        return new(s,Math.Max(close.AvailableAt,alternative.AvailableAt),c,a);
    }
}
public sealed record NativeRemainingPairMoment(decimal MeanAdvantage,decimal MeanCloseNet,decimal MeanAlternativeNet,
    decimal ProbabilityAlternativeBetter,decimal MeanPositiveAdvantage,decimal MeanNegativeAdvantage,
    decimal EffectiveRows,decimal? DayStandardError)
{
    public decimal EffectiveOrigins {get;init;}
    public decimal EffectiveDays {get;init;}
    public NativeDependenceSensitivityResult? Dependence {get;init;}
}
public sealed record NativeRemainingPairEstimate(string ComparisonKey,decimal AlternativeResidualUnits,long DecisionAt,
    string Information,int Rows,int DistinctOrigins,int Days,long LatestAvailableAt,
    NativeRemainingPairMoment MatchedPrior,NativeRemainingPairMoment Contextual)
{
    public bool IsCertifiedStatisticalBound=>false;
    public bool FullCapitalOpportunityPriceKnown=>false;
}

// Prequential conditional advantage learning, not a portfolio payoff.
// Matched prior and contextual estimates use identical mature outcome support.
// Geometry distances are dimensionless; no fitted threshold or outcome-based weight.
public static class NativeRemainingActionLearning
{
    static bool Valid(NativeRemainingPairState s)=>!string.IsNullOrWhiteSpace(s.Identity)&&
        !string.IsNullOrWhiteSpace(s.PositionIdentity)&&!string.IsNullOrWhiteSpace(s.ComparisonKey)&&
        s.Origin>0&&s.DecisionAt>s.Origin&&s.OriginalUnits>0m&&
        s.AlternativeResidualUnits>0m&&s.AlternativeResidualUnits<=s.OriginalUnits&&
        s.GeometryContext is {Length:3};
    // One exact geometry distance used by both paired and pooled methods.
    // Nullable array operands are checked in this method, not inside a
    // closure whose captured flow state the embedded compiler may lose.
    internal static decimal GeometryDistance(decimal[]? past,decimal[]? current)
    {
        if(past is not {Length:3}||current is not {Length:3})
            throw new ArgumentException("REMAINING_GEOMETRY_OPERANDS");
        decimal distance=0m;
        for(int i=0;i<3;i++)
            distance+=(decimal)Math.Abs(Math.Atan((double)past[i])-Math.Atan((double)current[i]));
        return distance/3m;
    }
    public static NativeRemainingPairEstimate? Estimate(IEnumerable<NativeRemainingPairFeedback> prefix,
        NativeRemainingPairState current,NativeEconomicActionInformation information,
        int minimumOrigins=24,int minimumDays=5,int? maximumRows=null)
    {
        if(minimumOrigins<2||minimumDays<2||maximumRows is int limit&&limit<minimumOrigins)
            throw new ArgumentException("REMAINING_LEARNING_SUPPORT");
        if(!Valid(current)||!NativeEconomicActionInformationWeights.Supports(current.MarketContext,information))return null;
        var eligible=prefix.Where(r=>Valid(r.State)&&r.State.ComparisonKey==current.ComparisonKey&&
            r.State.OriginalUnits==current.OriginalUnits&&r.State.AlternativeResidualUnits==current.AlternativeResidualUnits&&
            r.State.Origin<current.Origin&&r.State.DecisionAt<r.AvailableAt&&r.AvailableAt<current.DecisionAt)
            .OrderBy(r=>r.State.Origin).ThenBy(r=>r.State.Identity,StringComparer.Ordinal).ToArray();
        if(eligible.Select(r=>r.State.Identity).Distinct(StringComparer.Ordinal).Count()!=eligible.Length)
            throw new ArgumentException("REMAINING_LEARNING_DUPLICATE_IDENTITY");
        // A resource bound, when explicitly requested, applies to compatible
        // mature rows, not to the unrelated raw stream. The default uses the
        // full mature prefix. No historical amount is rescaled across volumes.
        var compatible=eligible.Where(r=>NativeEconomicActionInformationWeights.Supports(r.State.MarketContext,information));
        // A cap cannot split an origin and change its within-origin mixture.
        var groups=compatible.GroupBy(r=>r.State.Origin).ToArray();
        var retained=new List<IGrouping<long,NativeRemainingPairFeedback>>();
        int remaining=maximumRows??int.MaxValue;
        foreach(var group in groups.Reverse())
        {
            int count=group.Count();
            if(count>remaining)break;
            retained.Add(group);remaining-=count;
        }
        var rows=retained.AsEnumerable().Reverse().SelectMany(g=>g).ToArray();
        int origins=retained.Count;
        var days=rows.GroupBy(r=>r.State.Origin/86400000L).ToArray();
        if(origins<minimumOrigins||days.Length<minimumDays)return null;
        decimal Affinity(NativeRemainingPairFeedback r)
        {
            return NativeEconomicActionInformationWeights.Affinity(r.State.MarketContext,current.MarketContext,information)!.Value/
                (1m+GeometryDistance(r.State.GeometryContext,current.GeometryContext));
        }
        NativeRemainingPairMoment Moment(bool contextual)
        {
            var weighted=days.SelectMany(g=>{
                var a=g.GroupBy(r=>r.State.Origin).SelectMany(o=>o.Select(r=>
                    (Row:r,W:(contextual?Affinity(r):1m)/o.Count()))).ToArray();
                decimal mass=a.Sum(x=>x.W);
                return a.Select(x=>(x.Row,W:x.W/mass));
            }).ToArray();
            decimal total=weighted.Sum(x=>x.W);
            decimal Mean(Func<NativeRemainingPairFeedback,decimal> f)=>weighted.Sum(x=>x.W*f(x.Row))/total;
            var daily=weighted.GroupBy(x=>x.Row.State.Origin/86400000L)
                .Select(g=>g.Sum(x=>x.W*x.Row.Advantage)/g.Sum(x=>x.W)).ToArray();
            decimal mean=Mean(x=>x.Advantage),center=daily.Average();
            decimal? se=daily.Length<2?null:(decimal)Math.Sqrt((double)(daily.Sum(x=>(x-center)*(x-center))/(daily.Length*(daily.Length-1m))));
            return new(mean,Mean(x=>x.CloseNet),Mean(x=>x.AlternativeNet),Mean(x=>x.Advantage>0m?1m:0m),
                Mean(x=>Math.Max(0m,x.Advantage)),Mean(x=>Math.Max(0m,-x.Advantage)),
                total*total/weighted.Sum(x=>x.W*x.W),se)
            {
                EffectiveOrigins=total*total/weighted.GroupBy(x=>x.Row.State.Origin).Sum(g=>{decimal w=g.Sum(x=>x.W);return w*w;}),
                EffectiveDays=total*total/weighted.GroupBy(x=>x.Row.State.Origin/86400000L).Sum(g=>{decimal w=g.Sum(x=>x.W);return w*w;}),
                Dependence=NativeDependenceSensitivity.Assess(weighted.Select(x=>new NativeDependenceObservation(
                    x.Row.State.Origin,x.Row.AvailableAt,x.W,x.Row.Advantage)),current.DecisionAt)
            };
        }
        return new(current.ComparisonKey,current.AlternativeResidualUnits,current.DecisionAt,information.ToString(),
            rows.Length,origins,days.Length,rows.Max(r=>r.AvailableAt),Moment(false),Moment(true));
    }
}
