using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// The interval includes the origin through the actual maturity of the label.
// It is a conservative information-dependence proxy, not a reconstruction of
// the exact path or a claim that disjoint intervals are independent.
public sealed record NativeDependenceObservation(long Origin,long AvailableAt,decimal Weight,decimal Value,string? Instrument=null);
public sealed record NativeDependenceSensitivityResult(int Rows,int Origins,int OriginDays,int? ObservedInstruments,
    decimal RowWeightConcentration,decimal OriginWeightConcentration,decimal DayWeightConcentration,
    int OverlapComponents,decimal ComponentWeightConcentration,long MaximumInformationSpanMs,
    int RequiredLagDays,int EvaluatedLagDays,int LagPairs,decimal? DayScoreStandardError,
    decimal? PositiveBartlettStandardError,decimal? AutocorrelationAdjustedDayProxy,
    decimal? CombinedSupportProxy,bool LagSupportLimited)
{
    public bool StatisticalIndependenceCertified=>false;
    public bool PredictiveIntervalCoverageCertified=>false;
    public bool CrossInstrumentIndependenceCertified=>false;
}

// One shared calculation across estimators. Daily influence scores pool all
// contemporaneous instruments; no summation of per-symbol sample sizes.
// Missing days are not interpolated and negative autocovariance cannot make
// the reported uncertainty smaller. The lag rule is predeclared, not tuned
// against the outcome. These are sensitivity measures, NOT confidence bounds.
public static class NativeDependenceSensitivity
{
    const long Day=86400000L;
    public static NativeDependenceSensitivityResult? Assess(IEnumerable<NativeDependenceObservation> source,long decisionAt)
    {
        var rows=source.OrderBy(x=>x.Origin).ThenBy(x=>x.AvailableAt).ThenBy(x=>x.Weight).ThenBy(x=>x.Value).ToArray();
        if(rows.Length==0)return null;
        if(rows.Any(x=>x.Origin<=0||x.AvailableAt<=x.Origin||x.AvailableAt>=decisionAt||x.Weight<=0m))
            throw new ArgumentException("DEPENDENCE_NONMATURE_OR_INVALID_WEIGHT");
        decimal mass=rows.Sum(x=>x.Weight);
        decimal ESS(IEnumerable<decimal> weights)
        {
            decimal squares=weights.Sum(x=>{decimal w=x/mass;return w*w;});
            return squares>0m?1m/squares:0m;
        }
        var origins=rows.GroupBy(x=>x.Origin).ToArray();
        var days=rows.GroupBy(x=>x.Origin/Day).OrderBy(g=>g.Key).ToArray();
        decimal mean=rows.Sum(x=>x.Weight*x.Value)/mass;
        var scores=days.ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Weight/mass*(x.Value-mean)));
        decimal baseSquares=scores.Values.Sum(x=>x*x);
        long maxSpan=rows.Max(x=>x.AvailableAt-x.Origin);
        // Merge intersecting information intervals across instruments, incl.
        // shared endpoint. The resulting components are NOT independent blocks.
        var components=new List<decimal>();
        long through=rows[0].AvailableAt;decimal componentMass=0m;
        foreach(var x in rows)
        {
            if(x.Origin>through){components.Add(componentMass);componentMass=0m;through=x.AvailableAt;}
            through=Math.Max(through,x.AvailableAt);componentMass+=x.Weight;
        }
        components.Add(componentMass);
        decimal rowESS=ESS(rows.Select(x=>x.Weight)),originESS=ESS(origins.Select(g=>g.Sum(x=>x.Weight))),
            dayESS=ESS(days.Select(g=>g.Sum(x=>x.Weight))),componentESS=ESS(components);
        long overlapLag=rows.Max(x=>x.AvailableAt/Day-x.Origin/Day);
        int required=checked((int)Math.Max(overlapLag,(long)Math.Sqrt(days.Length)));
        int lag=Math.Min(required,days.Length-1),pairs=0;
        decimal added=0m;
        for(int k=1;k<=lag;k++)
        {
            decimal cross=0m;
            foreach(var x in scores)
                if(scores.TryGetValue(x.Key-k,out decimal previous)){cross+=x.Value*previous;pairs++;}
            added+=2m*(1m-k/(lag+1m))*Math.Max(0m,cross);
        }
        bool limited=days.Length<3||required>lag||days.Length<2L*required+1||pairs==0;
        decimal? iid=null,hac=null,adjusted=null,combined=null;
        if(days.Length>1)
        {
            decimal correction=days.Length/(days.Length-1m);
            iid=(decimal)Math.Sqrt((double)(baseSquares*correction));
            hac=(decimal)Math.Sqrt((double)((baseSquares+added)*correction));
            if(baseSquares>0m)
            {
                adjusted=dayESS*baseSquares/(baseSquares+added);
                combined=Math.Min(adjusted.Value,componentESS);
            }
        }
        int? instruments=rows.All(x=>!string.IsNullOrWhiteSpace(x.Instrument))?
            rows.Select(x=>x.Instrument).Distinct(StringComparer.Ordinal).Count():null;
        return new(rows.Length,origins.Length,days.Length,instruments,rowESS,originESS,dayESS,
            components.Count,componentESS,maxSpan,required,lag,pairs,iid,hac,adjusted,combined,limited);
    }
}
