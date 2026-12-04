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
        var p=model.PredictWithGross(q,out var gross,true)!;
        check(gross is not null&&gross.GrossPositiveProbability==.75m&&gross.PositiveGrossAmplitudeR==2m&&
            gross.NonpositiveGrossAmplitudeR==-4m&&gross.GrossMeanR==.5m,
            "gross direction and conditional amplitude are estimated independently from net direction");
        check(gross is not null&&gross.GrossPositiveNetPositiveProbability==.75m&&
            gross.GrossPositiveNetNonpositiveProbability==0m&&gross.GrossNonpositiveNetPositiveProbability==0m,
            "gross and net outcome categories preserve their joint rather than independent probabilities");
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
        var next=q with {Id="future",At=6*day};
        model.PredictWithGross(next,out var nextGross);
        reconstructed.PredictWithGross(next,out var reconstructedGross);
        check(nextGross is not null&&nextGross==reconstructedGross,
            "gross diagnostic forecasts reconstruct from the same strictly matured facts");
        check(reconstructed.Predict(next)==updated,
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
        var original=cost.Predict(q);
        var paired=cost.PredictWithGross(q,out var costGross);
        check(original==paired&&costGross is not null&&costGross.GrossPositiveProbability==1m&&
            costGross.PositiveGrossAmplitudeR==2m&&costGross.NonpositiveGrossAmplitudeR is null&&
            costGross.GrossPositiveNetPositiveProbability==0m&&costGross.GrossPositiveNetNonpositiveProbability==1m,
            "new diagnostics preserve original forecast values and keep empty amplitude groups unknown");
        check(cost.Predict(q)!.GrossPositiveNetNonpositiveProbability==1m,
            "positive gross amplitude consumed by authentic costs is identified separately from net opportunity");
    }
}
