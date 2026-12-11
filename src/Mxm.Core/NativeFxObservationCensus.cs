using System;
using System.Collections.Generic;
namespace Mxm.Core;

// Process-local observational counters; never feed the ledger, trade gates or restart authority.
// A comparison is diagnostic only, even when both directions are available at the same clock.
public sealed record NativeFxObservationCounts(long Opportunities,long Throttled,long Sampled,long Comparable,
    long ClockChanged,long NoRawRoute,long DirectionUnavailable,long DiagnosticException,int DistinctAssets,double TotalMs,double MaximumMs);
public sealed class NativeFxObservationCensus
{
    readonly HashSet<string> _assets=new(StringComparer.Ordinal);
    long _skipped,_sampled,_comparable,_clock,_route,_direction,_error;
    double _total,_max;
    public void Skip(string asset){_assets.Add(asset);_skipped++;}
    public void Observe(string asset,string status,double elapsedMs)
    {
        _assets.Add(asset);_sampled++;
        switch(status)
        {
            case "CONDITIONAL_COMPARISON":_comparable++;break;
            case "CLOCK_CHANGED":_clock++;break;
            case "NO_RAW_ROUTE":_route++;break;
            case "NATIVE_DIRECTION_UNAVAILABLE":_direction++;break;
            default:_error++;break;
        }
        if(double.IsFinite(elapsedMs)&&elapsedMs>=0){_total+=elapsedMs;_max=Math.Max(_max,elapsedMs);}
    }
    public NativeFxObservationCounts Snapshot()=>new(_skipped+_sampled,_skipped,_sampled,_comparable,_clock,_route,_direction,_error,_assets.Count,_total,_max);
}
