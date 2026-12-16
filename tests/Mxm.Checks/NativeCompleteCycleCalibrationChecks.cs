using Mxm.Core;
using Mxm.Cloud;
using System.Text.Json;

internal static class NativeCompleteCycleCalibrationChecks
{
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    public static void Run()
    {
        const long day=86_400_000L,now=20*day;
        NativeCompleteCycleOutcome Row(int n,decimal gross,bool own=false)=>new(
            (own?"own-":"reference-")+n,"S",1,1,n*day+1,n*day+10,n*day+100,n*day+101,
            1m,2m,gross,1m,0m,1m,0m,0m,gross-2m,"MODEL_REPLAY","REGISTERED_SOURCE_V1",
            new string('a',64),true,own);
        var source=Enumerable.Range(1,6).Select(n=>Row(n,n==2?-3m:5m)).ToList();
        source.Add(Row(3,-4m,true));
        source.Add(Row(7,10000m) with{AvailableAt=now});
        source.Add(Row(8,10000m) with{MonetaryComplete=false});
        var sample=NativeCausalMonetaryCalibration.SelectCompleteCycles(source,"S",1,1,now,now,"MODEL_REPLAY",5,5);
        Check(sample.Length==6&&sample.Any(x=>x.Outcome.Id=="own-3")&&!sample.Any(x=>x.Outcome.Id=="reference-3")&&
            sample.Any(x=>x.Outcome.NetEur<0),"COMPLETE_CYCLE_UNIQUE_ORIGIN_MATURITY_AND_LOSSES");
        Check(sample.Sum(x=>x.Weight)>0.999999999999999999999999m,"COMPLETE_CYCLE_DAY_MASS");
        Check(NativeCausalMonetaryCalibration.SelectCompleteCycles(source,"S",-1,1,now,now,"MODEL_REPLAY",5,5).Length==0,
            "COMPLETE_CYCLE_OTHER_DIRECTION_IS_NOT_IMPUTED");
        var delayed=Enumerable.Range(1,6).Select(i=>Row(i,i==2?-3m:5m) with{AvailableAt=15*day}).ToArray();
        var delayedSample=NativeCausalMonetaryCalibration.SelectCompleteCycles(delayed,"S",1,1,now,now,"MODEL_REPLAY",5,5);
        Check(delayedSample.Length==6&&delayedSample.Select(x=>x.Day).Distinct().Count()==6&&
            delayedSample.Any(x=>x.Outcome.NetEur<0)&&
            NativeCausalMonetaryCalibration.SelectCompleteCycles(delayed,"S",1,1,now,now,"MODEL_REPLAY",5,5,true).Length==0&&
            NativeCausalMonetaryCalibration.SelectCompleteCycles(delayed,"S",1,1,15*day,15*day,"MODEL_REPLAY",5,5).Length==0,
            "COMPLETE_CYCLE_ECONOMIC_ORIGIN_DAY_IS_NOT_LATE_RELEASE_DAY");
        // Peer information balances distinct clocks, not correlated row counts.
        const long peerCutoff=40*day;
        var peerRows=Enumerable.Range(1,25).Select(i=>Row(i,6m) with{Id="gbp-"+i,Symbol="GBPUSD"})
            .Concat(Enumerable.Range(1,25).Select(i=>Row(i,10m) with{Id="jpy-"+i,Symbol="USDJPY"}))
            .Append(Row(1,2m) with{Id="local-eur",Symbol="EURUSD"})
            .Append(Row(26,999m) with{Id="future",Symbol="GBPUSD",AvailableAt=peerCutoff})
            .Append(Row(27,999m) with{Id="unrelated",Symbol="XAUUSD"}).ToArray();
        var peer=NativeCausalMonetaryCalibration.EstimateCompleteCyclePeerInformation(peerRows,"EURUSD",1,1,peerCutoff,"MODEL_REPLAY");
        Check(peer is {LocalGrossPerRisk:1m,PeerGrossPerRisk:4m,CombinedGrossPerRisk:3.25m,
            LocalOrigins:1,LocalDays:1,PeerRows:50,PeerClocks:25,PeerDays:25,PeerSymbols:2,
            MaximumPeerRowShare:.5m,MinimumClocksAfterRemovingPeer:25,MinimumDaysAfterRemovingPeer:25,
            LocalSupport:false,HistoricalTaxonomyCertified:false,ExecutableAuthority:false}&&peer.LatestAvailableAt<peerCutoff,
            "COMPLETE_CYCLE_PEER_INFORMATION_CLOCK_BALANCE_AND_STRICT_MATURITY");
        Check(JsonSerializer.Serialize(NativeCausalMonetaryCalibration.EstimateCompleteCyclePeerInformation(peerRows.Reverse(),"EURUSD",1,1,peerCutoff,"MODEL_REPLAY"))==JsonSerializer.Serialize(peer),
            "COMPLETE_CYCLE_PEER_INFORMATION_ORDER_INVARIANT");
        var cold=NativeCausalMonetaryCalibration.EstimateCompleteCyclePeerInformation(peerRows.Where(x=>x.Symbol!="EURUSD"),
            "EURUSD",1,1,peerCutoff,"MODEL_REPLAY");
        Check(cold is {PeerOnly:true,LocalGrossPerRisk:null,CombinedGrossPerRisk:null,InformationGrossPerRisk:4m,
            LocalSupport:false,ExecutableAuthority:false,EveryDonorRemovalRetainsSupport:true}&&
            Math.Abs(cold.Donors.Sum(d=>d.EffectiveWeight)-1m)<.000000000000000000000001m,
            "COMPLETE_CYCLE_PEER_ONLY_INFORMATION_WITHOUT_LOCAL_MONETARY_AUTHORITY");
        var uneven=NativeCausalMonetaryCalibration.EstimateCompleteCyclePeerInformation(peerRows.Where(x=>x.Symbol!="USDJPY"||x.OriginAt<3*day),
            "EURUSD",1,1,peerCutoff,"MODEL_REPLAY");
        Check(uneven is {PeerClocks:25,PeerSymbols:2,EveryDonorRemovalRetainsSupport:false}&&
            uneven.Donors.Single(d=>d.Symbol=="GBPUSD") is {RemainingClocks:2,RemainingDays:2,RemainingSupport:false,RemainingPeerGrossPerRisk:null}&&
            uneven.Donors.Single(d=>d.Symbol=="USDJPY") is {RemainingClocks:25,RemainingDays:25,RemainingSupport:true,RemainingPeerGrossPerRisk:3m}&&
            Math.Abs(uneven.Donors.Single(d=>d.Symbol=="USDJPY").EffectiveWeight-.04m)<.000000000000000000000001m&&
            uneven.MaximumEffectiveDonorWeight>uneven.MaximumPeerRowShare,
            "COMPLETE_CYCLE_PEER_EFFECTIVE_MASS_AND_PAIRED_DONOR_REMOVAL");
        Check(NativeCausalMonetaryCalibration.EstimateCompleteCyclePeerInformation(peerRows.Where(x=>x.OriginAt<13*day),
            "EURUSD",1,1,peerCutoff,"MODEL_REPLAY") is null,
            "COMPLETE_CYCLE_PEER_CORRELATED_ROWS_DO_NOT_CREATE_CLOCK_SUPPORT");
        Check(NativeCausalMonetaryCalibration.EstimateCompleteCyclePeerInformation(peerRows,"UNKNOWN",1,1,peerCutoff,"MODEL_REPLAY") is null,
            "COMPLETE_CYCLE_PEER_UNKNOWN_TAXONOMY");
        decimal?[] Feature(NativeCompleteCycleOutcome r)=>new decimal?[]{r.OriginAt/day,r.Id=="own-3"?null:1m};
        var contextual=NativeCausalMonetaryCalibration.ContextualizeCompleteCycles(sample,new decimal?[]{1m,1m},Feature);
        Check(contextual.MatchedRows==6&&contextual.CompatibleColumns==1&&contextual.EffectiveDays<6m&&
            contextual.Samples[0].Weight>contextual.Samples[^1].Weight&&
            contextual.Samples.Select(x=>x.Outcome.Id).SequenceEqual(sample.Select(x=>x.Outcome.Id))&&
            contextual.Samples.Any(x=>x.Outcome.NetEur<0)&&Math.Abs(contextual.Samples.Sum(x=>x.Weight)-1m)<.000000000000000000000001m,
            "COMPLETE_CYCLE_CONTEXT_WEIGHT_RETAINS_ALL_MATURE_OUTCOMES");
        var noContext=NativeCausalMonetaryCalibration.ContextualizeCompleteCycles(sample,new decimal?[]{null,null},Feature);
        Check(noContext.MatchedRows==0&&noContext.Samples.Zip(sample).All(x=>Math.Abs(x.First.Weight-x.Second.Weight)<.000000000000000000000001m),
            "COMPLETE_CYCLE_CONTEXT_MISSING_NEUTRAL");
        var changedPayoff=sample.Select(x=>x with{Outcome=x.Outcome with{GrossEur=-x.Outcome.GrossEur}}).ToArray();
        var sameContext=NativeCausalMonetaryCalibration.ContextualizeCompleteCycles(changedPayoff,new decimal?[]{1m,1m},Feature);
        Check(sameContext.Samples.Select(x=>x.Weight).SequenceEqual(contextual.Samples.Select(x=>x.Weight)),
            "COMPLETE_CYCLE_CONTEXT_WEIGHT_DOES_NOT_SELECT_ON_PAYOFF");
        var projected=NativeCausalMonetaryCalibration.ProjectCompleteCycles(sample,300m,10m,-4m,_=>0m)!;
        Check(projected.Nets.Select((x,i)=>x==sample[i].Outcome.GrossEur/2m*10m-4m).All(x=>x),
            "COMPLETE_CYCLE_GROSS_REPRICED_COSTS_NOT_SCALED_HISTORICAL_NET");
        Check(NativeCausalMonetaryCalibration.ProjectCompleteCycles(sample,300m,10m,-4m,
            r=>r.Id=="own-3"?null:0m) is null,"COMPLETE_CYCLE_UNKNOWN_FUNDING_INVALIDATES_WHOLE_PROJECTION");
        var adapter=new NativeUnifiedCloudParityAdapter();
        Check(JsonSerializer.Serialize(adapter.ProjectCompleteCycles(sample,300m,10m,-4m,_=>0m))==
            JsonSerializer.Serialize(projected),"COMPLETE_CYCLE_CORE_NATIVE_ADAPTER_EXACT_COMPONENT_PARITY");
        decimal Risk(decimal units)=>units*.1m+Math.Max(1m,units*.01m);
        decimal legal=NativeContractVolumeSearch.Maximum(1,1,100,1,10,200,u=>Risk(u));
        Check(legal==90m&&Risk(legal)<=10m&&Risk(legal+1)>10m&&Math.Floor(10m/Risk(1m))==9m,
            "NONLINEAR_FEE_FLOOR_VOLUME_SEARCH_PRESERVES_ACTUAL_RISK_NOT_MINIMUM_UNIT_PROXY");
        Check(adapter.MaximumContractVolume(1,1,100,1,10,200,u=>Risk(u))==legal,
            "CONTRACT_VOLUME_CORE_NATIVE_ADAPTER_EXACT_COMPONENT_PARITY");
        Check(NativeContractVolumeSearch.Maximum(1,1,100,1,10,200,_=>null)==0m,
            "UNKNOWN_VOLUME_RISK_IS_NOT_ZERO");
        var gapDays=new long[]{1,2,10,11};
        var a=NativeRobustEconomicUtility.Evaluate(new[]{1m,2m,-1m,-2m},new[]{1m,1m,1m,1m},gapDays,300m);
        var b=NativeRobustEconomicUtility.Evaluate(new[]{1m,2m,-1m,-2m},new[]{1m,1m,1m,1m},gapDays,300m,true);
        Check(a.LowerMeanEur!=b.LowerMeanEur,"CALENDAR_HAC_DOES_NOT_CONCATENATE_MISSING_DAYS_AS_ADJACENT");
        // Independent two-day ratio-estimator check: day masses 3/4 and
        // 1/4, mean 0, influence +1.5/-1.5, Bartlett lag 1, SE 0.75.
        var unequal=NativeRobustEconomicUtility.Evaluate(new[]{1m,-3m},new[]{3m,1m},new long[]{1,2},300m,true);
        Check(unequal.MeanEur==0m&&unequal.PositiveProbability==.75m,
            "ROBUST_UTILITY_WEIGHTED_MONEY_AND_PROBABILITY");
        Check(Math.Abs((double)unequal.LowerMeanEur+1.645d*.75d)<1e-12,
            "ROBUST_UTILITY_HAC_TARGETS_SAME_WEIGHTED_MEAN");
        double expectedLog=.75d*Math.Log(301d/300d)+.25d*Math.Log(297d/300d);
        Check(Math.Abs(unequal.ExpectedLog-expectedLog)<1e-14,
            "ROBUST_UTILITY_LOG_TARGETS_SAME_PROBABILITY_MASS");
        var split=NativeRobustEconomicUtility.Evaluate(new[]{1m,1m,-3m},new[]{1m,2m,1m},new long[]{1,1,2},300m,true);
        Check(split.MeanEur==unequal.MeanEur&&split.LowerMeanEur==unequal.LowerMeanEur&&
            Math.Abs(split.LowerExpectedLog-unequal.LowerExpectedLog)<1e-14,
            "ROBUST_UTILITY_SPLITTING_WEIGHT_WITHIN_DAY_DOES_NOT_CREATE_SUPPORT");
        const decimal solvent=-.9999999999999999999999999999m;
        var edge=NativeRobustEconomicUtility.Evaluate(new[]{solvent,solvent},new[]{1m,1m},new long[]{1,2},1m,true);
        Check(double.IsFinite(edge.ExpectedLog)&&double.IsFinite(edge.LowerExpectedLog)&&edge.ExpectedLog< -20,
            "ROBUST_UTILITY_NEAR_BANKRUPTCY_IS_NOT_NUMERIC_BANKRUPTCY");
        var bankrupt=NativeRobustEconomicUtility.Evaluate(new[]{-1m,0m},new[]{1m,1m},new long[]{1,2},1m,true);
        Check(double.IsNegativeInfinity(bankrupt.LowerExpectedLog),"ROBUST_UTILITY_TRUE_BANKRUPTCY_REJECTED");
        var tiny=NativeRobustEconomicUtility.Evaluate(new[]{.0000000000000000000000000001m,.0000000000000000000000000001m},
            new[]{1m,1m},new long[]{1,2},1m,true);
        Check(tiny.ExpectedLog>0d,"ROBUST_UTILITY_TINY_POSITIVE_RETURN_NOT_ROUNDED_TO_ZERO");
        bool bad=false;
        try{NativeCausalMonetaryCalibration.SelectCompleteCycles(source.Append(Row(9,5m) with{NetEur=100m}),
            "S",1,1,now,now,"MODEL_REPLAY",5,5);}
        catch(ArgumentException){bad=true;}
        Check(bad,"COMPLETE_CYCLE_MONETARY_IDENTITY_REQUIRED");
        Console.WriteLine("COMPLETE_CYCLE_MATURITY_COST_VOLUME_CALENDAR_AND_NATIVE_COMPONENT_PARITY_PASS");
    }
}
