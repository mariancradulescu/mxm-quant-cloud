using Mxm.Core;

internal static class NativeSoftRegimeChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L,at=10*day;
        var a=new NativeRegimeTransitionState(1,1,1,null);
        var b=new NativeRegimeTransitionState(-1,-1,-1,null);
        var ctx=new NativeEurDecisionContext("A","FX",0,new[]{new NativeEurBarState(NativeBarTimeframe.H1,1,true)},0m,.1m,true)
            {RegimeTransition=a};
        NativeEurCalibrationOutcome Outcome(int i,decimal gross,NativeRegimeTransitionState state,long? available=null)
            =>new("EP"+i,"FAMILY",1,i*day,available??i*day,gross,gross-.2m,1m){Context=ctx with {RegimeTransition=state}};
        var history=new[]{Outcome(1,-2m,a),Outcome(2,2m,b),Outcome(3,-2m,a),Outcome(4,2m,b),Outcome(5,500m,a,at)};
        NativeEurPayoff? Estimate(string? mode,NativeEurDecisionContext? context=null,int days=2)
            =>NativeCenteredLifecycle.Estimate(history,"FAMILY",1,context??ctx,at,1m,0m,days,days,0m,true,softRegimeMode:mode);
        var baseline=Estimate(null)!;var fast=Estimate("FAST")!;var all=Estimate("ALL")!;
        check(baseline.GrossMeanEur==0m&&fast.GrossMeanEur<0m&&all.GrossMeanEur<fast.GrossMeanEur&&
            fast.Cohort!.EndsWith("SOFT_REGIME:FAST")&&all.Cohort!.EndsWith("SOFT_REGIME:ALL"),
            "soft weighting retains adverse matched outcomes and all baseline cohort days without future labels");
        check(fast.ReconciledEpisodes==baseline.ReconciledEpisodes&&all.ObservationDays==baseline.ObservationDays&&
            fast.EffectiveObservationDays<4m&&all.EffectiveObservationDays<fast.EffectiveObservationDays,
            "soft weighting reports effective day support instead of increasing sample count");
        var fallback=Estimate("ALL",days:4);
        check(fallback==Estimate(null,days:4),"insufficient effective days fall back to the original centered estimate");
        check(Estimate("ALL",ctx with {RegimeTransition=null})==Estimate(null,ctx with {RegimeTransition=null}),
            "missing target state does not invent a marginal context match");
        var repriced=NativeCenteredLifecycle.Reprice(fast,2m,.5m)!;
        check(repriced.GrossMeanEur==2m*fast.GrossMeanEur&&repriced.NetMeanEur<=repriced.GrossMeanEur-.5m,
            "weighted payoff retains actual candidate cost floor and common risk scaling");
    }
}
