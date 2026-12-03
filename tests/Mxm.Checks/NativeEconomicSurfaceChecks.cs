using Mxm.Core;

internal static class NativeEconomicSurfaceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var grid=NativeEconomicSurface.Grid(new Dictionary<string,string[]>{{"Admission",new[]{"off","on"}},
            {"Fill",new[]{"off","on"}},{"Context",new[]{"A","B","C"}}}).ToArray();
        check(grid.Length==12&&grid.Select(x=>string.Join(";",x.Select(y=>y.Key+"="+y.Value))).Distinct().Count()==12,
            "a lazy multidimensional grid enumerates every registered combination without duplicate coordinates");
        var interaction=NativeEconomicSurface.Interaction(10m,14m,17m,16m);
        check(interaction is {Complete:true,Difference:-5m},
            "joint economic gain need not equal the sum of individual improvements");
        check(NativeEconomicSurface.Interaction(null,14m,17m,16m) is {Complete:false,Difference:null,ObservedCorners:3},
            "an unobserved matrix corner is unknown rather than a zero-valued control");
        NativeEconomicSurfacePoint P(string id,decimal? net,decimal cost,params string[] reject)=>
            new(id,new(){{"Policy",id}},new(){{"Net",net},{"Cost",cost}},reject);
        var points=new[]{P("A",10m,2m),P("B",11m,3m),P("C",9m,4m),P("unsafe",50m,0m,"DD"),P("unknown",null,0m)};
        var directions=new Dictionary<string,bool>{{"Net",true},{"Cost",false}};
        check(NativeEconomicSurface.Pareto(points,directions).SequenceEqual(new[]{"A","B"}),
            "Pareto tradeoffs retain economic alternatives while excluding mandatory rejection and unknown money");
        check(NativeEconomicSurface.Pareto(points,directions,false).SequenceEqual(new[]{"unsafe"}),
            "the explicitly diagnostic frontier is separate from constrained qualification");
        var audit=new NativeEconomicDecisionAudit();
        NativeOpportunityRewardPrediction Forecast(string id,decimal net)=>new(id,100,"D","F",8,3,99,1m,.5m,net,
            .6m,1m,-1m,.5m,.1m,.1m,2m);
        NativeOpportunitySourceOutcome Outcome(string id,decimal gross,decimal net)=>new("D",id,"EURUSD","F",1,100,200,200,gross,net,1m);
        audit.Add(Forecast("gross-failed",.5m),Outcome("gross-failed",-1m,-1.2m));
        audit.Add(Forecast("cost-destroyed",.5m),Outcome("cost-destroyed",.1m,-.1m));
        audit.Add(Forecast("missed",-.1m),Outcome("missed",2m,1.8m));
        var total=audit.Snapshot().Single(x=>x.Axis=="ALL");
        check(total is {Count:3,FalseFavorable:2,FalseFromGrossFailure:1,FalseFromCostDestruction:1,MissedPositive:1,MissedExceptional:1}
            &&total.FalseFavorableLossR==1.3m&&total.MissedPositiveRewardR==1.8m,
            "gross prediction failure, cost destruction and missed exceptional amplitude have distinct exact monetary diagnostics");
        bool duplicate=false;
        try{audit.Add(Forecast("missed",-.1m),Outcome("missed",2m,1.8m));}catch(ArgumentException){duplicate=true;}
        check(duplicate,"duplicate prediction-outcome identities cannot inflate economic diagnostic counts");
        bool future=false;
        try{audit.Add(Forecast("future",.1m) with {LatestOutcomeAt=100},Outcome("future",1m,.8m));}catch(ArgumentException){future=true;}
        check(future,"outcomes available at the prediction clock are not admitted as preceding knowledge");
    }
}
