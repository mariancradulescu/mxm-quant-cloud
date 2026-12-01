using Mxm.Core;
using S=Mxm.Core.NativeStageMonetaryLearning;

internal static class NativeStageMonetaryLearningChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L,at=10*day;
        var a=new S.Forecast(at-day,2m,2m,.2m,0m,at-day-1,2m,1.8m,.6m,1.8m);
        var f=a with {At=at-day+1,Units=1m,Risk=1m,Gross=1m,Net=.8m,OriginalAdjustedNet=.8m};
        var e=new S.Episode("A","X","F",1,a.At,f.At,f.At+1,f.At+2,1m,2m,1m,-.5m,-.7m,.2m,0m,a,f);
        check(S.Valid(e)&&S.Receipt(e,S.Stage.Admission) is null&&S.Receipt(e,S.Stage.Fill)==f,
            "stage learning excludes resized admission residual but retains actual fill residual");
        check(!S.Valid(e with {Fill=f with {Units=2m}})&&!S.Valid(e with {FillRisk=2m})&&
            !S.Valid(e with {Net=-1m})&&!S.Valid(e with {Fill=f with {FittedThrough=f.At}}),
            "stage labels require exact fill units risk costs and prior fit");
        var learner=new S.Learner();learner.Observe(e);
        var now=f with {At=at};
        var fill=learner.Predict("X","F",1,S.Stage.Fill,now);
        var admission=learner.Predict("X","F",1,S.Stage.Admission,now);
        check(fill.Observations==1&&fill.Days==1&&fill.Net==.425m&&fill.Gross==.625m&&
            fill.Positive==.45m&&admission.Observations==0&&admission.Net==now.Net,
            "stage-specific signed correction never merges admission and fill labels");
        check(learner.Predict("Y","F",1,S.Stage.Fill,now).Observations==0&&
            learner.Predict("X","F",-1,S.Stage.Fill,now).Observations==0,
            "local shadow residuals do not silently transfer across symbol or side");
        bool future=false,duplicate=false;
        try{learner.Predict("X","F",1,S.Stage.Fill,now with {At=e.AvailableAt});}catch(ArgumentException){future=true;}
        try{learner.Observe(e);}catch(ArgumentException){duplicate=true;}
        check(future&&duplicate,"stage learner rejects equal-clock availability and duplicate episode");
        var full=e with {Id="B",FilledUnits=2m,Fill=f with {Units=2m},AvailableAt=e.AvailableAt+1};
        learner.Observe(full);
        check(learner.Predict("X","F",1,S.Stage.Fill,now).Observations==2&&
            learner.Predict("X","F",1,S.Stage.Admission,now).Observations==1,
            "same-volume episode remains one identity with two distinct stage receipts");
    }
}
