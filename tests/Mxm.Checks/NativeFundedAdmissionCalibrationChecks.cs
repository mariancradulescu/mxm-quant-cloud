using Mxm.Core;

internal static class NativeFundedAdmissionCalibrationChecks
{
    internal static void Run(Action<bool,string> check)
    {
        NativeStageMonetaryLearningChecks.Run(check);
        const long day=86_400_000L,at=10*day;
        var raw=new NativeEurPayoff(50,7,2m,1m,1.5m,.5m,.6m,-2m,4m)
            {ExpectedShortfallEur=-1m,LatestEligibleObservationAt=at-1};
        var a=NativeFundedAdmissionCalibration.Adjust(raw,Array.Empty<NativeFundedAdmissionCalibration.Error>(),"X","F",1,at,2m,.5m);
        check(a.NetMeanEur==raw.NetMeanEur&&a.NetLowerEur==raw.NetLowerEur&&a.FundedFeedback?.Count==0,
            "no funded feedback retains original estimate and original selection protections");
        var receipt=new NativeEurOpportunity(at,"X","F",1,2m,4m,2m,.5m,0m,10m,2m,0m,0m,300m,a,"LONG_PENDING");
        var error=NativeFundedAdmissionCalibration.Observe(receipt,"X","F",1,at,at+1,at+10,at+20,2m,2m,.25m,-.25m);
        check(error is {GrossR:-.875m,NetR:-.875m,PositiveError:-.6m},"funded feedback compares realized money with unadjusted admission forecast");
        check(NativeFundedAdmissionCalibration.Observe(receipt,"X","F",1,at,at+1,at+10,at+20,1m,2m,.25m,-.25m) is null,
            "resized fill is never mislabeled as same-volume admission error");
        check(NativeFundedAdmissionCalibration.Observe(receipt,"X","F",1,at,at+1,at+10,at+9,2m,2m,.25m,-.25m) is null,
            "feedback needs reconciled outcome no earlier than close");
        var negative=new NativeFundedAdmissionCalibration.Error("X","F",1,at-day,-1m,-1m,-.5m);
        var future=negative with {AvailableAt=at,NetR=100m};
        var other=negative with {Family="OTHER",NetR=100m};
        var corrected=NativeFundedAdmissionCalibration.Adjust(raw,new[]{negative,future,other},"X","F",1,at,2m,.5m);
        check(corrected.FundedFeedback is {Count:1,Days:1,LatestAvailableAt:long t}&&t==at-day&&
            corrected.NetMeanEur==1m&&corrected.ObservedPositiveNetFraction==.475m&&corrected.NetLowerEur<corrected.NetMeanEur,
            "strict maturity and family matching prevent future and unrelated feedback; signed correction has regularized uncertainty");
        var positive=negative with {GrossR=1m,NetR=1m,PositiveError=.4m};
        var raised=NativeFundedAdmissionCalibration.Adjust(raw,new[]{positive},"X","F",1,at,2m,.5m);
        check(raised.NetMeanEur==2m&&raised.ObservedPositiveNetFraction==.7m,
            "legitimate positive residual can improve expected value, not just add a rejection filter");
        var local=Enumerable.Range(1,3).Select(i=>negative with {AvailableAt=at-i*day}).ToArray();
        var pooled=local.Append(positive with {Symbol="Y"}).ToArray();
        var supported=NativeFundedAdmissionCalibration.Adjust(raw,pooled,"X","F",1,at,2m,.5m);
        check(supported.FundedFeedback is {Scope:"SYMBOL_FAMILY_SIDE",Count:3,Days:3},
            "local matured support takes precedence over broader transfer without profit-based selection");
        check(NativeFundedAdmissionCalibration.Adjust(raw,new[]{negative with {Side=-1}},"X","F",1,at,2m,.5m).FundedFeedback?.Count==0,
            "direction-specific residual support is not invented from opposite-side outcomes");
    }
}
