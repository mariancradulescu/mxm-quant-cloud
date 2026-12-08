using System;
using Mxm.Core;
public static class NativeInstrumentIntentionCalibrationChecks
{
    public static void Run(Action<bool,string> check)
    {
        const long day=86400000L;
        var c=new NativeInstrumentIntentionCalibration();
        NativeInstrumentIntentionFeedback F(string id,long t,decimal e,decimal? prior=null)=>new(id,t,t+1,t+2,e,e,prior,prior);
        c.Observe(F("a",day,2m),2*day);
        check(c.Estimate(2*day) is null,"calibration requires two origin days for uncertainty");
        c.Observe(F("b",2*day,4m),3*day);
        c.Observe(F("c",2*day,6m),3*day);
        var fit=c.Estimate(3*day);
        check(fit is {Origins:2,Days:2,NetCorrection:3.5m,NetBlend:0m},"geometry multiplicity cannot increase origin or day mass");
        c.Observe(F("d",3*day,2m,2m),4*day);
        c.Observe(F("e",4*day,2m,2m),5*day);
        fit=c.Estimate(5*day);
        check(fit is {ValidationDays:2,NetBlend:1m,GrossBlend:1m}&&fit.LatestAvailableAt<5*day,"only prior prequential feedback activates correction");
        bool future=false;try{c.Observe(F("f",5*day,1m),5*day+2);}catch(ArgumentException){future=true;}
        check(future,"equal-clock feedback not available");
        bool duplicate=false;try{c.Observe(F("a",day,2m),6*day);}catch(ArgumentException){duplicate=true;}
        check(duplicate,"calibration rejects repeated economic identity");
        var adverse=new NativeInstrumentIntentionCalibration();
        adverse.Observe(F("x",day,-2m,2m),2*day);adverse.Observe(F("y",2*day,-2m,2m),3*day);
        check(adverse.Estimate(3*day) is {NetBlend:0m},"failed past correction leaves original forecast intact");
    }
}
