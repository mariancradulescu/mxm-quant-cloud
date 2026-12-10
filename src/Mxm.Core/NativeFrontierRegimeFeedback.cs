using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Policy/generator identity is separate from the concrete action and physical
// geometry. EUR outcome compatibility is explicitly required; comparable
// dated terms do not certify historical tariff continuity.
public sealed record NativeFrontierRegimeLabel(string Identity,string PolicyIdentity,string GeometryIdentity,string Source,
    long Origin,long AvailableAt,decimal Risk,decimal Target,decimal?[] Features,
    decimal ForecastGross,decimal ForecastNet,decimal ActualGross,decimal ActualNet);
public sealed record NativeFrontierRegimeAdjustment(string Status,decimal Delta,int RecentRows,int RecentDays,
    int ExtendedRows,int ExtendedDays,int TransferredRows,int Conflicts,long? LatestAvailableAt,string? SupportIdentity)
{
    public bool ConfidenceCoverageCertified=>false;
}
public static class NativeFrontierRegimeFeedback
{
    const long Day=86400000L;
    static bool Shape(decimal a,decimal b)=>a>0m&&b>0m&&Math.Min(a,b)>=Math.Max(a,b)/2m;
    // Explicit, fixed experiment windows. Require observed impulse and at
    // least one more shared local feature; never impute a missing feature.
    static bool Context(decimal?[] a,decimal?[] b)
    {
        if(a.Length!=9||b.Length!=9||a[0] is not decimal x||b[0] is not decimal y||Math.Sign(x)!=Math.Sign(y))return false;
        int n=0;
        for(int i=1;i<5;i++)
        {
            if(a[i] is not decimal u||b[i] is not decimal w)continue;
            if(Math.Sign(u)!=Math.Sign(w))return false;
            n++;
        }
        // Relational features are used when jointly observed, not when absent.
        for(int i=5;i<9;i++)
            if(a[i] is decimal u&&b[i] is decimal w&&Math.Sign(u)!=Math.Sign(w))return false;
        return n>=1;
    }
    public static NativeFrontierRegimeAdjustment Assess(IEnumerable<NativeFrontierRegimeLabel> history,string policy,
        decimal risk,decimal target,decimal?[] features,long at,string source)
    {
        var mature=history.Where(x=>x.PolicyIdentity==policy&&x.Origin>0&&x.AvailableAt>x.Origin&&x.AvailableAt<at&&
            x.Origin>=at-56*Day).ToArray();
        int conflicts=0;
        var canonical=new List<NativeFrontierRegimeLabel>();
        foreach(var g in mature.GroupBy(x=>x.Origin).OrderBy(g=>g.Key))
        {
            var a=g.OrderBy(x=>x.Identity,StringComparer.Ordinal).ToArray();
            // The same concrete normalized shape and outcomes must agree.
            // Source-specific identities are retained; they are not duplicate
            // observations. Conflicting overlapping origins have no authority.
            var f=a[0];
            if(a.Any(x=>x.Risk!=f.Risk||x.Target!=f.Target||x.AvailableAt!=f.AvailableAt||
                !x.Features.SequenceEqual(f.Features)||x.ForecastGross!=f.ForecastGross||x.ForecastNet!=f.ForecastNet||
                x.ActualGross!=f.ActualGross||x.ActualNet!=f.ActualNet)){conflicts++;continue;}
            if(Shape(f.Risk,risk)&&Shape(f.Target,target)&&Context(f.Features,features))canonical.Add(f);
        }
        var recent=canonical.Where(x=>x.Origin>=at-14*Day).ToArray();var extended=canonical.ToArray();
        int Days(NativeFrontierRegimeLabel[] rows)=>rows.Select(x=>x.Origin/Day).Distinct().Count();
        NativeFrontierRegimeAdjustment Result(string status,decimal delta=0m)=>new(status,delta,recent.Length,Days(recent),
            extended.Length,Days(extended),extended.Count(x=>x.Source!=source),conflicts,
            extended.Length==0?null:extended.Max(x=>x.AvailableAt),
            extended.Length==0?null:NativeActionTargets.Hash(new{policy,risk,target,features,at,Rows=extended}));
        if(recent.Length<24||Days(recent)<5||extended.Length<24||Days(extended)<5)
            return Result("RECENT_OR_EXTENDED_MATURE_SUPPORT_INSUFFICIENT");
        NativePairedAdvantageSensitivity Measure(NativeFrontierRegimeLabel[] rows,bool gross,int direction)
        {
            var counts=rows.GroupBy(x=>x.Origin/Day).ToDictionary(g=>g.Key,g=>g.Count());
            return NativeDependenceSensitivity.PairedAdvantage(rows.Select(x=>new NativeDependenceObservation(x.Origin,x.AvailableAt,
                1m/counts[x.Origin/Day],direction*(gross?x.ActualGross-x.ForecastGross:x.ActualNet-x.ForecastNet))),at);
        }
        foreach(int direction in new[]{-1,1})
        {
            var results=new[]{Measure(recent,true,direction),Measure(recent,false,direction),
                Measure(extended,true,direction),Measure(extended,false,direction)};
            if(results.All(x=>x.Eligible))
                return Result(direction<0?"MATURE_RECENT_AND_EXTENDED_OVERSTATEMENT":"MATURE_RECENT_AND_EXTENDED_UNDERSTATEMENT",
                    direction*results.Min(x=>x.AdjustedAdvantage!.Value));
        }
        return Result("NO_STABLE_BRUT_NET_RESIDUAL_DIRECTION");
    }
}
