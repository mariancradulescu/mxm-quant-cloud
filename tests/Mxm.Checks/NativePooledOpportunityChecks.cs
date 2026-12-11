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

        NativeOpportunityObservation Shape(long t,decimal stop,decimal net,string source="S")
        {
            var a=A(t,source) with {Stop=stop};
            var y=new NativeEconomicActionOutcome(a,t+2,t+3,t+4,t+4,100m,101m,net+1m,1m,0m,0m,0m,0m,net,1m,"MODEL",true,true);
            return new(a,y,t+4,false,2m);
        }
        var shape=new[]{Shape(day,95m,4m),Shape(day+10,99m,-4m),
            Shape(2*day,95m,4m),Shape(2*day+10,99m,-4m),
            Shape(3*day,95m,100m),Shape(day+20,95m,100m,"OTHER")};
        var current=A(3*day+20);
        var flat=NativePooledOpportunityEconomics.EstimateGeometry(shape,current,false,2,2);
        var kernel=NativePooledOpportunityEconomics.EstimateGeometry(shape,current,true,2,2);
        check(flat is {Identities:4,Origins:4,Days:2}&&kernel is {Identities:4,Origins:4,Days:2}&&
              flat.IntentionNet==0m&&kernel.IntentionNet>0m&&kernel.ObservedWorstLoss==flat.ObservedWorstLoss&&
              kernel.LatestAvailableAt<3*day&&kernel.OccupiedMarginEurHours==2m,
              "geometry kernel changes causal estimate on identical mature prior-day support, without reducing worst observed loss");
        var opposite=current with {Side=-1,Stop=105m,Target=95m};
        check(NativePooledOpportunityEconomics.EstimateGeometry(shape,opposite,true,2,2) is null&&
              NativePooledOpportunityEconomics.EstimateGeometry(shape,current with {Units=2m},true,2,2) is null&&
              NativePooledOpportunityEconomics.EstimateGeometry(shape,current with {CostScenario=0},true,2,2) is null&&
              NativePooledOpportunityEconomics.EstimateGeometry(shape,current with {ExecutionRecipe="OTHER"},true,2,2) is null,
              "geometry pooling cannot cross direction, units, cost or execution recipe");

        // A matched regime uses only current/prior closed-state information.
        // On each prior day one positive and one negative origin are present.
        // A one-origin prior pseudocount makes the mixture 50/50.
        int? Regime(NativeEconomicAction a)=>a.Origin%day==0||a.Origin==current.Origin?1:0;
        var expanding=NativePooledOpportunityEconomics.EstimateContext(shape,current,Regime,false,2,2);
        var conditional=NativePooledOpportunityEconomics.EstimateContext(shape,current,Regime,true,2,2);
        check(expanding is {Identities:4,Origins:4,Days:2}&&conditional is {Identities:4,Origins:4,Days:2}&&
              expanding.IntentionNet==0m&&Math.Abs(conditional.IntentionNet-2m)<.000000000001m&&
              conditional.ObservedWorstLoss==expanding.ObservedWorstLoss&&conditional.LatestAvailableAt<3*day,
              "expanding context mixture uses matched prior-day origins without removing adverse history");
        var missing=NativePooledOpportunityEconomics.EstimateContext(shape,current,_=>null,true,2,2);
        check(missing is not null&&missing.IntentionNet==expanding!.IntentionNet,
              "unknown current context falls back to the same expanding prior");
    }
}
