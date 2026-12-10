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
public sealed record NativeFrozenConditionalScenario(string Identity,long AvailableAt,decimal Weight,
    decimal Gross,decimal Debit,decimal Net);
public sealed record NativeFrozenConditionalDistribution(decimal Gross,decimal Debit,decimal Net,
    decimal AggregateDebitCorrection,decimal MeanLoss,decimal EmpiricalWorstLoss,
    decimal ConservativeLossProxy,decimal Uncertainty,decimal PositiveProbability,
    decimal Q10,decimal Q50,decimal Q90,int Rows,int Days,decimal EffectiveDaysProxy,
    long LatestAvailableAt,string EvidenceIdentity,NativeFrozenConditionalScenario[] Scenarios)
{
    public decimal Lower=>Net-Uncertainty;
    public NativeDependenceSensitivityResult? Dependence {get;init;}
    // Residual scenarios are not a pathwise executable loss bound.
    public bool ContinuousRiskCertified=>false;
}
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
    // Distinct experimental residual distribution, not a reconstruction of
    // missing original price paths. Day-balanced joint gross/debit residuals
    // preserve their observed dependence. Shrink only their common center.
    // Unknown component-level correction remains an aggregate debit term.
    public static NativeFrozenConditionalDistribution? FitCoherent(
        IEnumerable<NativeFrozenActionFeedback> prefix,string key,string expert,long at,
        decimal gross,decimal net,decimal originalUncertainty,decimal originalWorstLoss,
        int maximumRows=168,int minimumRows=24,int minimumDays=5,decimal shrinkPriorRows=24m)
    {
        if(originalUncertainty<0m||originalWorstLoss<0m||minimumRows<2||minimumDays<2||
            maximumRows<minimumRows||shrinkPriorRows<0m)return null;
        var rows=prefix.Where(x=>Valid(x)&&x.TargetKey==key&&x.Expert==expert&&x.AvailableAt<at)
            .OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Identity,StringComparer.Ordinal).TakeLast(maximumRows).ToArray();
        if(rows.Select(x=>x.Identity).Distinct().Count()!=rows.Length)
            throw new ArgumentException("COHERENT_CALIBRATION_DUPLICATE");
        var days=rows.GroupBy(x=>x.AvailableAt/Day).OrderBy(g=>g.Key).ToArray();
        if(rows.Length<minimumRows||days.Length<minimumDays)return null;
        decimal G(NativeFrozenActionFeedback x)=>x.ActualGross-x.ForecastGross;
        decimal D(NativeFrozenActionFeedback x)=>(x.ActualGross-x.ActualNet)-(x.ForecastGross-x.ForecastNet);
        decimal meanG=days.Average(d=>d.Average(G)),meanD=days.Average(d=>d.Average(D));
        decimal shrink=rows.Length/(rows.Length+shrinkPriorRows);
        var scenarios=days.SelectMany(day=>day.Select(x=>{
            decimal g=gross+G(x)-(1m-shrink)*meanG;
            decimal d=gross-net+D(x)-(1m-shrink)*meanD;
            return new NativeFrozenConditionalScenario(x.Identity,x.AvailableAt,
                1m/days.Length/day.Count(),g,d,g-d);
        })).ToArray();
        decimal mass=scenarios.Sum(x=>x.Weight);
        decimal Mean(Func<NativeFrozenConditionalScenario,decimal> f)=>scenarios.Sum(x=>x.Weight*f(x))/mass;
        decimal mg=Mean(x=>x.Gross),md=Mean(x=>x.Debit),mn=mg-md;
        if(Math.Abs(mn-Mean(x=>x.Net))>1e-18m)throw new InvalidOperationException("COHERENT_RESIDUAL_MONEY_IDENTITY");
        var clusters=days.Select(d=>d.Average(x=>G(x)-D(x))).ToArray();
        decimal center=clusters.Average(),squares=clusters.Sum(x=>(x-center)*(x-center));
        // Bartlett positive-autocovariance inflation over chronological
        // observed day clusters, using only exact calendar lags. Negative
        // autocovariance cannot reduce the IID uncertainty. This is a
        // sensitivity proxy, not a confidence coverage certification.
        int lagCap=Math.Min(days.Length-1,(int)Math.Sqrt(days.Length));
        decimal inflation=1m;
        if(squares>0m)
        {
            var byDay=days.Select((d,i)=>(d.Key,Value:clusters[i]-center)).ToDictionary(x=>x.Key,x=>x.Value);
            for(int lag=1;lag<=lagCap;lag++)
            {
                decimal cross=byDay.Sum(x=>byDay.TryGetValue(x.Key-lag,out var past)?x.Value*past:0m);
                inflation+=2m*(1m-lag/(lagCap+1m))*Math.Max(0m,cross/squares);
            }
        }
        decimal se=(decimal)Math.Sqrt((double)(squares/(days.Length*(days.Length-1m))*inflation));
        decimal Quantile(decimal p)
        {
            decimal sum=0m;
            foreach(var x in scenarios.OrderBy(x=>x.Net).ThenBy(x=>x.Identity,StringComparer.Ordinal))
            {sum+=x.Weight;if(sum>=mass*p)return x.Net;}
            return scenarios.Max(x=>x.Net);
        }
        decimal worst=scenarios.Max(x=>Math.Max(0m,-x.Net));
        string id=NativeActionTargets.Hash(new {Recipe="DAY_BALANCED_JOINT_RESIDUAL_V1",key,expert,at,
            gross,net,originalUncertainty,originalWorstLoss,maximumRows,minimumRows,minimumDays,shrinkPriorRows,
            Support=rows});
        return new(mg,md,mn,md-(gross-net),Mean(x=>Math.Max(0m,-x.Net)),worst,
            Math.Max(worst,originalWorstLoss),originalUncertainty+se,Mean(x=>x.Net>0m?1m:0m),
            Quantile(.1m),Quantile(.5m),Quantile(.9m),rows.Length,days.Length,days.Length/inflation,
            rows.Max(x=>x.AvailableAt),id,scenarios)
        {Dependence=NativeDependenceSensitivity.Assess(rows.Select(x=>new NativeDependenceObservation(
            x.DecisionAt,x.AvailableAt,1m/days.Single(d=>d.Key==x.AvailableAt/Day).Count(),G(x)-D(x))),at)};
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

public sealed record NativeSelectedActionFeedback(string Identity,int Side,string Regime,long Origin,long AvailableAt,
    decimal Gross,decimal Net);
public sealed record NativeSelectedActionVeto(bool Veto,string Status,int Rows,int Days,long? LatestAvailableAt,
    decimal? GrossWaitAdvantage,decimal? NetWaitAdvantage,decimal? GrossAdjusted,decimal? NetAdjusted,
    string? SupportIdentity)
{
    public bool ConfidenceCoverageCertified=>false;
}
// Separate conditional action-label veto. No counterfactual fill or common
// portfolio profit is claimed. Missing support preserves the existing policy.
public static class NativeSelectedActionRegime
{
    const long Day=86400000L;
    public static string? State(int side,decimal?[] features)
    {
        if(side is not (1 or -1)||features.Length!=9||features[1] is not decimal trend||
            features[4] is not decimal range)return null;
        return Math.Sign(side*trend)+"/"+Math.Sign(range);
    }
    public static NativeSelectedActionVeto Assess(IEnumerable<NativeSelectedActionFeedback> prefix,
        int side,string? regime,long decisionAt)
    {
        if(regime is null)return new(false,"MISSING_REGIME_CONTEXT",0,0,null,null,null,null,null,null);
        var rows=prefix.Where(x=>x.Side==side&&x.Regime==regime&&x.Origin>0&&x.Origin<x.AvailableAt&&
            x.AvailableAt<decisionAt).OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Identity,StringComparer.Ordinal).TakeLast(168).ToArray();
        if(rows.Select(x=>x.Identity).Distinct(StringComparer.Ordinal).Count()!=rows.Length||
            rows.Select(x=>x.Origin).Distinct().Count()!=rows.Length)
            throw new ArgumentException("SELECTED_ACTION_VETO_DUPLICATE_ORIGIN");
        var days=rows.GroupBy(x=>x.Origin/Day).ToDictionary(g=>g.Key,g=>g.Count());
        if(rows.Length<24||days.Count<5)return new(false,"INSUFFICIENT_MATURE_REGIME_SUPPORT",rows.Length,days.Count,
            rows.Length==0?null:rows.Max(x=>x.AvailableAt),null,null,null,null,null);
        NativePairedAdvantageSensitivity Measure(Func<NativeSelectedActionFeedback,decimal> amount)=>
            NativeDependenceSensitivity.PairedAdvantage(rows.Select(x=>new NativeDependenceObservation(x.Origin,x.AvailableAt,
                1m/days[x.Origin/Day],-amount(x))),decisionAt);
        var gross=Measure(x=>x.Gross);var net=Measure(x=>x.Net);
        bool veto=gross.Eligible&&net.Eligible;
        return new(veto,veto?"SUPPORTED_WAIT_OVER_SELECTED_ACTION":"NO_SUPPORTED_JOINT_GROSS_NET_WAIT_ADVANTAGE",
            rows.Length,days.Count,rows.Max(x=>x.AvailableAt),gross.MeanAdvantage,net.MeanAdvantage,
            gross.AdjustedAdvantage,net.AdjustedAdvantage,NativeActionTargets.Hash(new{side,regime,decisionAt,rows}));
    }
}
