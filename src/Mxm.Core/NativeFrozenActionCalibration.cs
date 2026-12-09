using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Frozen V3 forecasts are not refitted. Fit a new causal economic correction
// on compatible, completed monetary residuals; day-balanced, never future.
public sealed record NativeFrozenActionFeedback(string Identity,string TargetKey,string Expert,long DecisionAt,long AvailableAt,
    decimal ForecastGross,decimal ForecastNet,decimal ActualGross,decimal ActualNet);
public sealed record NativeFrozenActionAdjustment(decimal Gross,decimal Net,decimal Lower,decimal GrossResidual,decimal DebitResidual,
    int Rows,int Days,long LatestAvailableAt);
public sealed record NativeFrozenActionCalibrationTrial(string Identity,string TargetKey,string Expert,long DecisionAt,long AvailableAt,
    decimal ActualGross,decimal ActualNet,bool RawSelected,bool AdjustedSelected);
public static class NativeFrozenActionCalibration
{
    const long Day=86400000L;
    static bool Valid(NativeFrozenActionFeedback x)=>!string.IsNullOrWhiteSpace(x.Identity)&&!string.IsNullOrWhiteSpace(x.TargetKey)&&
        !string.IsNullOrWhiteSpace(x.Expert)&&x.DecisionAt>0&&x.AvailableAt>x.DecisionAt;
    public static NativeFrozenActionAdjustment? Fit(IEnumerable<NativeFrozenActionFeedback> prefix,string key,string expert,long at,
        decimal gross,decimal net,decimal uncertainty)
    {
        if(uncertainty<0m)return null;
        var rows=prefix.Where(x=>Valid(x)&&x.TargetKey==key&&x.Expert==expert&&x.AvailableAt<at)
            .OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Identity,StringComparer.Ordinal).TakeLast(168).ToArray();
        if(rows.Select(x=>x.Identity).Distinct().Count()!=rows.Length)throw new ArgumentException("FROZEN_CALIBRATION_DUPLICATE");
        var days=rows.GroupBy(x=>x.AvailableAt/Day).ToArray();
        if(rows.Length<24||days.Length<5)return null;
        var g=days.Select(d=>d.Average(x=>x.ActualGross-x.ForecastGross)).ToArray();
        var debit=days.Select(d=>d.Average(x=>(x.ActualGross-x.ActualNet)-(x.ForecastGross-x.ForecastNet))).ToArray();
        var n=days.Select(d=>d.Average(x=>x.ActualNet-x.ForecastNet)).ToArray();
        decimal shrink=rows.Length/(rows.Length+24m),dg=shrink*g.Average(),dd=shrink*debit.Average();
        decimal mean=n.Average();
        decimal se=(decimal)Math.Sqrt((double)(n.Sum(x=>(x-mean)*(x-mean))/(n.Length*(n.Length-1m))));
        return new(gross+dg,net+dg-dd,net+dg-dd-uncertainty-se,dg,dd,rows.Length,days.Length,rows.Max(x=>x.AvailableAt));
    }
    public static bool UseAdjustment(IEnumerable<NativeFrozenActionCalibrationTrial> prefix,string key,string expert,long at)
    {
        var rows=prefix.Where(x=>x.TargetKey==key&&x.Expert==expert&&x.DecisionAt<x.AvailableAt&&x.AvailableAt<at)
            .OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Identity,StringComparer.Ordinal).TakeLast(168).ToArray();
        if(rows.Select(x=>x.Identity).Distinct().Count()!=rows.Length)throw new ArgumentException("FROZEN_TRIAL_DUPLICATE");
        var days=rows.GroupBy(x=>x.AvailableAt/Day).ToArray();
        if(rows.Length<24||days.Length<5||days.Count(d=>d.Any(x=>x.RawSelected!=x.AdjustedSelected))<3)return false;
        decimal Change(NativeFrozenActionCalibrationTrial x)=>(x.AdjustedSelected?1m:0m)-(x.RawSelected?1m:0m);
        return days.Average(d=>d.Average(x=>Change(x)*x.ActualGross))>0m&&
            days.Average(d=>d.Average(x=>Change(x)*x.ActualNet))>0m;
    }
}
