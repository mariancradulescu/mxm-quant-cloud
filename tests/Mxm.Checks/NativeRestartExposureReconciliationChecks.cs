using System.Text.Json;
using Mxm.Core;
internal static class NativeRestartExposureReconciliationChecks
{
    internal static void Run(Action<bool,string> check)
    {
        string label="MXM/"+new string('a',64);
        var p=new NativeRecoveryPosition("P","EURUSD",1,60m,10,1m,2m,8m,.9m,null,label,"");
        var q=new NativeRecoveryPending("O2","GBPUSD",-1,20m,20,1m,4m,1.1m,null,"MXM/"+new string('b',64),"");
        var d1=new NativeRecoveryDeal("D1","O1","P","EURUSD",1,100m,1m,10,"Opening","Filled",label,"");
        var d2=new NativeRecoveryDeal("D2","O3","P","EURUSD",-1,40m,1m,30,"Closing","Filled",label,"");
        var s=new NativeRecoverySnapshot("A","EUR",40,300m,302m,8m,294m,0m,new[]{p},new[]{q},
            Array.Empty<NativeRecoveryOrder>(),new[]{d1,d2},Array.Empty<NativeRecoverySettlement>(),Array.Empty<NativeRecoveryCashflow>());
        NativeAcquiredRecovery A(NativeRecoverySnapshot x)=>new("OBSERVED",x,true,true,true,false,0,0,4m,Array.Empty<string>(),null);
        var first=NativeRestartExposureReconciliation.Assess(A(s));
        // New object graph, no reference to prior acquisition/session/model.
        var clone=JsonSerializer.Deserialize<NativeRecoverySnapshot>(JsonSerializer.Serialize(s))!;
        var second=NativeRestartExposureReconciliation.Assess(A(clone));
        check(JsonSerializer.Serialize(first)==JsonSerializer.Serialize(second),"stateless held and pending readback reconstructs identical observation from new source object graph");
        check(first.AllHeldVolumeArithmeticMatched&&first.Held[0].ReconstructedUnits==60m&&first.AllPendingIdentityObserved&&first.JointMarginEstimateEur==12m,"partial close and current pending margin arithmetic");
        check(!first.OrdersEnabled&&!first.MayRepeatRequest&&!first.GlobalDrawdownCertified&&!first.LifetimeHistoryCertified,"restart arithmetic never authorizes orders or certifies lifetime history");
        var missing=NativeRestartExposureReconciliation.Assess(A(s with {Deals=new[]{d2}}));
        check(!missing.AllHeldVolumeArithmeticMatched&&!missing.OrdersEnabled,"missing opening history is not reconstructed from current held units");
        var wrong=NativeRestartExposureReconciliation.Assess(A(s with {Deals=new[]{d1,d2 with {Symbol="GBPUSD"}}}));
        check(!wrong.AllHeldVolumeArithmeticMatched,"contradictory deal instrument fails held arithmetic");
        var duplicate=NativeRestartExposureReconciliation.Assess(A(s with {Pending=new[]{q with {Label=label}}}));
        check(duplicate.AmbiguousRequestIdentities.Length==1&&!duplicate.MayRepeatRequest,"same creation label across different exposure identities is ambiguous");
        var terminal=new NativeRecoveryOrder("O2","GBPUSD","",-1,20m,0m,20,"Cancelled",q.Label,"");
        check(!NativeRestartExposureReconciliation.Assess(A(s with {Orders=new[]{terminal}})).AllPendingIdentityObserved,"terminal historical order cannot silently reconcile active pending");
        var unknownMargin=NativeRestartExposureReconciliation.Assess(A(s with {Pending=new[]{q with {EstimatedMarginEur=null}}}));
        check(unknownMargin.JointMarginEstimateEur is null,"missing pending margin remains unknown");
        check(NativeRestartExposureReconciliation.Assess(A(s) with {CurrentInventoryStable=false}).Status=="RETRY_NATIVE_SOURCE","unstable inventory cannot supply restart reconciliation");
    }
}
