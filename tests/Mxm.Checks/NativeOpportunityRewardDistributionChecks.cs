using Mxm.Core;

internal static class NativeOpportunityRewardDistributionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000;
        NativeOpportunitySourceOutcome Row(string id,int d,decimal net,decimal? gross=null)=>
            new("OBSERVER",id,"X","F",1,d*day,d*day+1,d*day+2,gross??net+1m,net,1m);
        var rows=Enumerable.Range(1,4).Select(d=>Row(d.ToString(),d,d==4?-5m:1m)).ToArray();
        var model=new NativeOpportunityRewardDistribution("OBSERVER",2,2);
        foreach(var r in rows)model.Observe(r);
        var q=new NativeOpportunitySourceQuery("new","X","F",1,5*day);
        var p=model.Predict(q,true)!;
        check(p.PositiveNetProbability==.75m&&p.NetMeanR==-.5m&&p.BreakEvenPositiveProbability==5m/6m,
            "high probability of profit does not compensate an adverse gain-loss amplitude asymmetry");
        check(p.PositiveNetAmplitudeR==1m&&p.NegativeNetAmplitudeR==-5m&&p.CostMeanR==1m,
            "probability, conditional reward amplitudes and gross-to-net cost are separate causal heads");
        var label=Row("new",5,4m);
        model.Observe(label);
        var updated=model.Predict(q with {Id="future",At=6*day})!;
        check(model.NewlyIssuedPredictions==1&&model.MaturedIssuedPredictions==1&&updated.NetMeanR>p.NetMeanR,
            "a newly issued forecast receives its later identified result and changes future economic predictions");
        var reconstructed=new NativeOpportunityRewardDistribution("OBSERVER",2,2);
        foreach(var r in rows.Append(label))reconstructed.Observe(r);
        check(reconstructed.Predict(q with {Id="future",At=6*day})==updated,
            "incremental reward distribution reconstructs exactly from accessible maturity facts, without a saved model");
        bool rejected=false;
        try{model.Predict(q with {At=label.AvailableAt});}catch(ArgumentException){rejected=true;}
        check(rejected,"equal-clock feedback cannot alter an economic distribution forecast");
        rejected=false;
        try{model.Observe(Row("other",7,100m) with {Domain="FINANCED_ADMISSION"});}catch(ArgumentException){rejected=true;}
        check(rejected,"observer information and financed-stage monetary feedback cannot share a domain");
        var dense=new NativeOpportunityRewardDistribution("OBSERVER",2,2);
        for(int i=0;i<100;i++)dense.Observe(Row("dense"+i,1,1m));
        dense.Observe(Row("sparse",2,-5m));
        check(dense.Predict(q)!.NetMeanR==-2m,"overlapping opportunities in one day do not supply a hundred independent daily votes");
        var cost=new NativeOpportunityRewardDistribution("OBSERVER",2,2);
        cost.Observe(Row("cost1",1,-.5m,2m));cost.Observe(Row("cost2",2,-.5m,2m));
        check(cost.Predict(q)!.GrossPositiveNetNonpositiveProbability==1m,
            "positive gross amplitude consumed by authentic costs is identified separately from net opportunity");
    }
}
