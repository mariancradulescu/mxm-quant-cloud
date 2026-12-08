using System;
using System.Linq;
using Mxm.Core;
public static class NativePooledOpportunityChecks
{
    public static void Run(Action<bool,string> check)
    {
        const long day=86400000L;
        NativeEconomicAction A(long t,string source="S")=>new("X",t,t+1,1,1m,100m,1m,95m,105m,t+100,2,"R",source);
        NativeOpportunityObservation O(long t,decimal net)
        {
            var a=A(t);
            var y=new NativeEconomicActionOutcome(a,t+2,t+3,t+4,t+4,100m,101m,net+1m,1m,0m,0m,0m,0m,net,1m,"MODEL",true,true);
            return new(a,y,t+4,false,2m);
        }
        var a=O(day,4m);var b=O(2*day,-2m);
        var refusal=new NativeOpportunityObservation(A(3*day),null,3*day+2,true,1m);
        var future=O(5*day,100m);
        var x=NativePooledOpportunityEconomics.Estimate(new[]{a,b,refusal,future},A(4*day),2,2);
        check(x is {Origins:3,ExecutedOrigins:2,Days:3,ObservedWorstLoss:2m}&&
            Math.Abs(x!.IntentionNet-2m/3m)<.000000000001m&&x.LatestAvailableAt<4*day+1,
            "pooled opportunity strict maturity, true refusal, and full conditional monetary expectancy");
        check(NativePooledOpportunityEconomics.Estimate(new[]{a,b},A(4*day,"OTHER"),2,2) is null,
            "pooled opportunity source identity isolation");
        check(NativePooledOpportunityEconomics.Estimate(new[]{a,refusal},A(4*day),2,2) is null,
            "refusals cannot replace mature execution support");
        check(!(a with {Outcome=a.Outcome! with {Net=999m}}).Valid(),"pooled opportunity rejects monetary mismatch");
        bool duplicate=false;try{NativePooledOpportunityEconomics.Estimate(new[]{a,a,b},A(4*day),2,2);}catch(ArgumentException){duplicate=true;}
        check(duplicate,"pooled opportunity duplicate identity is not additional support");
    }
}
