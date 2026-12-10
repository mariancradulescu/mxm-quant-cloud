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
    public decimal DirectOverlapWeightSupportProxy {get;init;}
    public decimal? DirectOverlapScoreStandardError {get;init;}
    public decimal? DirectOverlapCombinedSupportProxy {get;init;}
    public long DirectlyOverlappingPairs {get;init;}
    public int DistinctInformationIntervals {get;init;}
    public string ObservedVarianceStatus {get;init;}="UNASSESSED";
    public bool StatisticalIndependenceCertified=>false;
    public bool PredictiveIntervalCoverageCertified=>false;
    public bool CrossInstrumentIndependenceCertified=>false;
}

// One shared calculation across estimators. Daily influence scores pool all
// contemporaneous instruments; no summation of per-symbol sample sizes.
// Missing days are not interpolated and negative autocovariance cannot make
// the reported uncertainty smaller. The lag rule is predeclared, not tuned
// against the outcome. These are sensitivity measures, NOT confidence bounds.
public sealed record NativePairedAdvantageSensitivity(decimal MeanAdvantage,decimal? Uncertainty,
    decimal? AdjustedAdvantage,bool Eligible,string Status,NativeDependenceSensitivityResult? Support)
{
    public bool ConfidenceCoverageCertified=>false;
}
public static class NativeDependenceSensitivity
{
    // Conditional policy guard, not a significance test or a confidence interval.
    // The existing five-day maturity floor is applied also to the dependence
    // support proxy. It must not be interpreted as five independent observations.
    public static NativePairedAdvantageSensitivity PairedAdvantage(IEnumerable<NativeDependenceObservation> source,long decisionAt)
    {
        var rows=source.OrderBy(x=>x.Origin).ThenBy(x=>x.AvailableAt).ToArray();
        var support=Assess(rows,decisionAt);
        if(support is null)return new(0m,null,null,false,"NO_MATCHED_MATURE_SUPPORT",null);
        decimal mass=rows.Sum(x=>x.Weight),mean=rows.Sum(x=>x.Value*x.Weight)/mass;
        if(support.ObservedVarianceStatus!="VARIATION_OBSERVED")
            return new(mean,null,null,false,support.ObservedVarianceStatus+"_UNCERTAINTY_UNRESOLVED",support);
        if(support.LagSupportLimited||support.CombinedSupportProxy is not >=5m||
            support.PositiveBartlettStandardError is not decimal hac)
            return new(mean,null,null,false,"DEPENDENCE_SUPPORT_INSUFFICIENT",support);
        long through=rows[0].AvailableAt;decimal score=0m;var components=new List<decimal>();
        foreach(var row in rows)
        {
            if(row.Origin>through){components.Add(score);score=0m;through=row.AvailableAt;}
            through=Math.Max(through,row.AvailableAt);
            score+=row.Weight/mass*(row.Value-mean);
        }
        components.Add(score);
        if(components.Count<2)return new(mean,null,null,false,"DEPENDENCE_SUPPORT_INSUFFICIENT",support);
        decimal overlap=(decimal)Math.Sqrt((double)(components.Count/(decimal)(components.Count-1)*components.Sum(x=>x*x)));
        decimal uncertainty=Math.Max(hac,overlap),adjusted=mean-uncertainty;
        return new(mean,uncertainty,adjusted,adjusted>0m,
            adjusted>0m?"POSITIVE_CONDITIONAL_PAIRED_SENSITIVITY":"NONPOSITIVE_PAIRED_SENSITIVITY",support);
    }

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
        decimal rowVariance=rows.Sum(x=>x.Weight/mass*(x.Value-mean)*(x.Value-mean));
        // Direct intersections are distinct from transitive connectedness.
        // This sensitivity allows maximal absolute score covariance for every
        // directly intersecting pair. It does NOT certify independence of the
        // other pairs and does not replace the active component guard.
        var active=new PriorityQueue<(decimal Weight,decimal Score),long>();
        decimal activeWeight=0m,activeScore=0m,pairWeight=0m,pairScore=0m;
        long overlapPairs=0;
        foreach(var x in rows)
        {
            while(active.TryPeek(out var expired,out long end)&&end<x.Origin)
            {active.Dequeue();activeWeight-=expired.Weight;activeScore-=expired.Score;}
            decimal w=x.Weight/mass,score=Math.Abs(w*(x.Value-mean));
            pairWeight+=w*w+2m*w*activeWeight;
            pairScore+=score*score+2m*score*activeScore;
            overlapPairs+=active.Count;
            active.Enqueue((w,score),x.AvailableAt);activeWeight+=w;activeScore+=score;
        }
        decimal directSupport=1m/pairWeight;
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
            components.Count,componentESS,maxSpan,required,lag,pairs,iid,hac,adjusted,combined,limited)
        {
            DirectOverlapWeightSupportProxy=directSupport,DirectlyOverlappingPairs=overlapPairs,
            DirectOverlapScoreStandardError=days.Length>1?
                (decimal)Math.Sqrt((double)(pairScore*days.Length/(days.Length-1m))):null,
            DirectOverlapCombinedSupportProxy=adjusted is decimal a?Math.Min(a,directSupport):null,
            DistinctInformationIntervals=rows.Select(x=>(x.Origin,x.AvailableAt,x.Instrument)).Distinct().Count(),
            ObservedVarianceStatus=rows.All(x=>x.Value==rows[0].Value)?(rows[0].Value==0m?"CONSTANT_ZERO":"CONSTANT_NONZERO"):
                rowVariance==0m?"NUMERICAL_VARIANCE_UNRESOLVED":
                baseSquares==0m?"WITHIN_DAY_SCORE_CANCELLATION":"VARIATION_OBSERVED"
        };
    }
}
