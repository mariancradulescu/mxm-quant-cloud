using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// A separate calibration of the monetary intention forecast, not a change
// to the actual tariff, settlement, risk or geometry. All observations are
// conditional labels, not independently funded portfolio trades.
public sealed record NativeInstrumentIntentionFeedback(string Identity,long Origin,long DecisionAt,long AvailableAt,
    decimal GrossErrorPerMargin,decimal NetErrorPerMargin,decimal? PriorGrossCorrection,decimal? PriorNetCorrection);
public sealed record NativeInstrumentIntentionFit(int Origins,int Days,int ValidationDays,long LatestAvailableAt,
    decimal GrossCorrection,decimal NetCorrection,decimal GrossDayStandardError,decimal NetDayStandardError,
    decimal GrossBlend,decimal NetBlend)
{
    public decimal LowerNetAdjustmentPerMargin=>NetBlend*(NetCorrection-NetDayStandardError);
    public bool PortfolioProfitCertified=>false;
}
// The caller isolates source/symbol/side/horizon/cost strata. One mass per
// origin, one mass per UTC origin day; many geometries/volumes cannot inflate
// the number of independent observations. Exact replay reconstructs this
// accumulator from the causal prefix; RAM state is merely an acceleration.
// All matured history is eligible, without a permanent 168/24/5 window.
public sealed class NativeInstrumentIntentionCalibration
{
    sealed class Origin
    {
        public int Count,Validation;
        public decimal Gross,Net,GN,GD,NN,ND;
    }
    readonly Dictionary<long,Origin> origins=new();
    readonly HashSet<string> identities=new(StringComparer.Ordinal);
    long latest;
    public void Observe(NativeInstrumentIntentionFeedback f,long asOf)
    {
        if(string.IsNullOrWhiteSpace(f.Identity)||f.Origin<=0||f.DecisionAt<=f.Origin||
            f.AvailableAt<=f.DecisionAt||f.AvailableAt>=asOf||
            f.PriorGrossCorrection.HasValue!=f.PriorNetCorrection.HasValue)
            throw new ArgumentException("INSTRUMENT_INTENTION_FEEDBACK_CAUSALITY");
        if(!identities.Add(f.Identity))throw new ArgumentException("INSTRUMENT_INTENTION_DUPLICATE_IDENTITY");
        if(!origins.TryGetValue(f.Origin,out var o))origins.Add(f.Origin,o=new Origin());
        o.Count++;o.Gross+=f.GrossErrorPerMargin;o.Net+=f.NetErrorPerMargin;
        if(f.PriorGrossCorrection is decimal g&&f.PriorNetCorrection is decimal n)
        {
            // Previous correction was produced before this outcome matured.
            // Least-squares blend fitted only on actual prequential errors.
            o.Validation++;o.GN+=f.GrossErrorPerMargin*g;o.GD+=g*g;
            o.NN+=f.NetErrorPerMargin*n;o.ND+=n*n;
        }
        latest=Math.Max(latest,f.AvailableAt);
    }
    public NativeInstrumentIntentionFit? Estimate(long asOf)
    {
        if(latest>=asOf||origins.Keys.Any(t=>t>=asOf))throw new ArgumentException("INSTRUMENT_INTENTION_PREFIX_CLOCK");
        var days=origins.OrderBy(x=>x.Key).GroupBy(x=>x.Key/86400000L).Select(g=>g.Select(x=>x.Value).ToArray()).ToArray();
        if(days.Length<2)return null; // mathematical minimum for day standard error
        var gross=days.Select(d=>d.Average(o=>o.Gross/o.Count)).ToArray();
        var net=days.Select(d=>d.Average(o=>o.Net/o.Count)).ToArray();
        decimal SE(decimal[] x){decimal m=x.Average();return (decimal)Math.Sqrt((double)(x.Sum(y=>(y-m)*(y-m))/(x.Length*(x.Length-1m))));}
        var validation=days.Select(d=>d.Where(o=>o.Validation>0).ToArray()).Where(d=>d.Length>0).ToArray();
        decimal Blend(Func<Origin,decimal> numerator,Func<Origin,decimal> denominator)
        {
            if(validation.Length<2)return 0m;
            decimal den=validation.Sum(d=>d.Average(o=>denominator(o)/o.Validation));
            if(den<=0m)return 0m;
            return Math.Clamp(validation.Sum(d=>d.Average(o=>numerator(o)/o.Validation))/den,0m,1m);
        }
        return new(origins.Count,days.Length,validation.Length,latest,gross.Average(),net.Average(),SE(gross),SE(net),
            Blend(o=>o.GN,o=>o.GD),Blend(o=>o.NN,o=>o.ND));
    }
}
