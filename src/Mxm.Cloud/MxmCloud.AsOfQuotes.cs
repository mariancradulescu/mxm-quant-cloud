using System;
using System.Collections.Generic;
using cAlgo.API;
using cAlgo.API.Internals;
using Mxm.Core;
namespace cAlgo.Robots;
public partial class MxmCloud
{
    void ReportNativeStartupBoundary()
    {
#if MXM_HISTORICAL_WORKER_VALIDATION
        const bool historicalOnly=true;
#else
        const bool historicalOnly=false;
#endif
        var algo=typeof(MxmCloud).Assembly;var core=typeof(NativeFundedLedger).Assembly;
        string Framework(System.Reflection.Assembly assembly)=>
            System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>(assembly)?.FrameworkName??"";
        var guard=Mxm.Cloud.NativeHistoricalWorkerGuard.Assess(RunningMode.ToString(),Framework(algo),Framework(core),
            Environment.Version,historicalOnly);
        Print("MXM_NATIVE_START_IDENTITY_V2 "+System.Text.Json.JsonSerializer.Serialize(new{
            Stage="ONSTART_ENTERED",Guard=guard,AlgorithmModule=algo.ManifestModule.ModuleVersionId,
            CoreModule=core.ManifestModule.ModuleVersionId,CredentialIsolationCertified=false,OrdersEnabled=false}));
        if(!guard.Allowed)throw new InvalidOperationException(guard.Reason);
        Print("MXM_NATIVE_START_BOUNDARY_V1 runtime={0} mode={1}; orders disabled.",Environment.Version,RunningMode.ToString());
    }
    static NativeAsOfBidAskSelection ReadNativeAsOfTicks(Ticks ticks,long at,long maximumAgeMs)
    {
        int count=ticks.Count;
        var observed=new Dictionary<int,(DateTime Time,double Bid,double Ask)>();
        try
        {
            var selected=NativeAsOfBidAsk.Resolve(count,at,maximumAgeMs,i=>{
                var t=ticks[i];observed.Add(i,(t.Time,t.Bid,t.Ask));
                if(!double.IsFinite(t.Bid)||!double.IsFinite(t.Ask))throw new ArgumentException("NATIVE_NONFINITE_TICK");
                return new(Stamp(t.Time),(decimal)t.Bid,(decimal)t.Ask);
            });
            if(ticks.Count!=count)return new("NATIVE_SNAPSHOT_CHANGED",null,selected.RowsRead,false);
            foreach(var pair in observed)
            {
                var t=ticks[pair.Key];
                if((t.Time,t.Bid,t.Ask)!=pair.Value)return new("NATIVE_SCANNED_TICKS_CHANGED",null,selected.RowsRead,false);
            }
            return selected;
        }
        catch(Exception){return new("NATIVE_SNAPSHOT_READ_UNAVAILABLE",null,observed.Count,false);}
    }
}
