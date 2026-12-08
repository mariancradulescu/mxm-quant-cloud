using System;
using Mxm.Core;
public static class NativeRegimeComponentChecks
{
    public static void Run(Action<bool,string> check)
    {
        const long day=86400000L;
        var learner=new NativeRegimeComponentLearning();
        var full=new NativeComponentCorrection(2m,1m,0m);
        var wrong=new NativeComponentCorrection(-2m,1m,0m);
        NativeRegimeComponentFeedback F(string id,int d,decimal g,decimal n,NativeComponentCorrection? a=null,NativeComponentCorrection? b=null)
            =>new(id,d*day,d*day+1,d*day+2,g,n,a,b);
        learner.Observe(F("a",1,2m,1m),2*day);
        check(learner.Estimate(2*day) is null,"regime requires distinct days");
        learner.Observe(F("b",2,2m,1m,full,wrong),3*day);
        learner.Observe(F("c",3,2m,1m,full,wrong),4*day);
        var fit=learner.Estimate(4*day);
        check(fit is {SelectedExpert:"FULL",ValidationDays:2}&&fit.Applied.Gross==2m&&fit.Applied.Debit==1m&&fit.Applied.Net==1m,
            "gross and signed debit correction jointly determine net");
        learner.Observe(F("d",4,-4m,-5m,full,wrong),5*day);
        learner.Observe(F("e",5,-4m,-5m,full,wrong),6*day);
        fit=learner.Estimate(6*day);
        check(fit is {CandidateChangeDay:4*day,ChangeStrength:>0m}&&fit.Regime.Gross<fit.Full.Gross&&fit.EffectiveRegimeDays>2m,
            "causal regime relevance retains older observations");
        check(learner.Estimate(7*day)==fit,"unchanged mature prefix reuses exact estimate");
        bool future=false;try{learner.Observe(F("f",6,1m,1m),6*day+2);}catch(ArgumentException){future=true;}
        check(future,"strict maturation");
    }
}
