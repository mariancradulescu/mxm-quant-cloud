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
        source[0]=source[0] with{SignedFinancingEur=-.25m,NetEur=source[0].NetEur-.25m};
        source.Add(Row(3,-4m,true));
        source.Add(Row(7,10000m) with{AvailableAt=now});
        source.Add(Row(8,10000m) with{MonetaryComplete=false});
        var sample=NativeCausalMonetaryCalibration.SelectCompleteCycles(source,"S",1,1,now,now,"MODEL_REPLAY",5,5);
        Check(sample.Length==6&&sample.Any(x=>x.Outcome.Id=="own-3")&&!sample.Any(x=>x.Outcome.Id=="reference-3")&&
            sample.Any(x=>x.Outcome.NetEur<0),"COMPLETE_CYCLE_UNIQUE_ORIGIN_MATURITY_AND_LOSSES");
        Check(sample.Any(x=>x.Outcome.SignedFinancingEur==-0.25m),
            "COMPLETE_CYCLE_SIGNED_DEBIT_IS_NOT_POSITIVE_COST_COLUMN");
        Check(sample.Sum(x=>x.Weight)>0.999999999999999999999999m,"COMPLETE_CYCLE_DAY_MASS");
        Check(NativeCausalMonetaryCalibration.SelectCompleteCycles(source,"S",-1,1,now,now,"MODEL_REPLAY",5,5).Length==0,
            "COMPLETE_CYCLE_OTHER_DIRECTION_IS_NOT_IMPUTED");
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
        bool bad=false;
        try{NativeCausalMonetaryCalibration.SelectCompleteCycles(source.Append(Row(9,5m) with{NetEur=100m}),
            "S",1,1,now,now,"MODEL_REPLAY",5,5);}
        catch(ArgumentException){bad=true;}
        Check(bad,"COMPLETE_CYCLE_MONETARY_IDENTITY_REQUIRED");
        Console.WriteLine("COMPLETE_CYCLE_MATURITY_COST_VOLUME_CALENDAR_AND_NATIVE_COMPONENT_PARITY_PASS");
    }
}
