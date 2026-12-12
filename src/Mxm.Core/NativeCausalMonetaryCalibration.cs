using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;

// Realized monetary labels, not bar-direction proxies. Risk is the label's
// normalization basis; it is not a future risk feature used to predict.
public sealed record NativeMaturedEconomicOutcome(string PositionId,string Symbol,string Family,int Side,
    long DecisionAt,long ClosedAt,long AvailableAt,decimal NetEur,decimal RiskEur,string Population);
public sealed record NativeCausalMonetaryForecast(decimal FamilyMeanNetR,decimal FamilyPositiveFraction,
    decimal LocalMeanNetR,decimal LocalPositiveFraction,int FamilyDays,int LocalDays);

public sealed partial class NativeCausalMonetaryCalibration
{
    const long Day=86_400_000L;
    sealed class Daily
    {
        public decimal NetR;
        public int Count,Positive;
    }
    readonly Dictionary<(string Family,int Side),Dictionary<long,Daily>> pooled=new();
    readonly Dictionary<(string Symbol,string Family,int Side),Dictionary<long,Daily>> local=new();
    readonly HashSet<string> ids=new(StringComparer.Ordinal);
    long latest=-1;
    public static bool Valid(NativeMaturedEconomicOutcome x)=>!string.IsNullOrWhiteSpace(x.PositionId)&&
        !string.IsNullOrWhiteSpace(x.Symbol)&&!string.IsNullOrWhiteSpace(x.Family)&&
        x.Side is 1 or -1&&x.DecisionAt>0&&x.DecisionAt<x.ClosedAt&&x.ClosedAt<=x.AvailableAt&&x.RiskEur>0m;
    static void Add<TKey>(Dictionary<TKey,Dictionary<long,Daily>> store,TKey key,NativeMaturedEconomicOutcome row)
        where TKey:notnull
    {
        if(!store.TryGetValue(key,out var days))store.Add(key,days=new());
        long day=row.AvailableAt/Day;
        if(!days.TryGetValue(day,out var value))days.Add(day,value=new());
        value.NetR+=row.NetEur/row.RiskEur;value.Count++;
        if(row.NetEur>0m)value.Positive++;
    }
    public void Observe(NativeMaturedEconomicOutcome row)
    {
        if(!Valid(row)||row.AvailableAt<latest||!ids.Add(row.PositionId))
            throw new ArgumentException("CAUSAL_MONETARY_LABEL_IDENTITY_OR_ORDER");
        Add(pooled,(row.Family,row.Side),row);Add(local,(row.Symbol,row.Family,row.Side),row);
        latest=row.AvailableAt;
    }
    static (decimal Mean,decimal Positive,int Days) Mean(Dictionary<long,Daily> days)
        =>(days.Values.Average(d=>d.NetR/d.Count),days.Values.Average(d=>(decimal)d.Positive/d.Count),days.Count);
    public NativeCausalMonetaryForecast? Estimate(string symbol,string family,int side,long decisionAt)
    {
        if(decisionAt<=latest)throw new ArgumentException("CAUSAL_MONETARY_LABEL_NOT_MATURE_BEFORE_DECISION");
        if(!pooled.TryGetValue((family,side),out var familyDays))return null;
        var f=Mean(familyDays);
        if(!local.TryGetValue((symbol,family,side),out var localDays))
            return new(f.Mean,f.Positive,f.Mean,f.Positive,f.Days,0);
        var l=Mean(localDays);
        // Fixed three-day pooled prior, matching the existing realized
        // feedback shrinkage scale. No retrospective parameter selection.
        const decimal prior=3m;
        return new(f.Mean,f.Positive,(l.Mean*l.Days+prior*f.Mean)/(l.Days+prior),
            (l.Positive*l.Days+prior*f.Positive)/(l.Days+prior),f.Days,l.Days);
    }
}
