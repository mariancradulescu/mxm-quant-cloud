using System.Text.Json;
using Mxm.Core;
internal static class NativeInformationResidualChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L;
        var rows=Enumerable.Range(1,8).SelectMany(d=>Enumerable.Range(0,8).Select(i=>
        {
            decimal local=i/10m,delta=i%2==0?1m:-1m;long at=d*day+i+1;
            return new NativeMatchedInformationObservation(d+"/"+i,"X/H1/4","A",at,at+100,
                new[]{new NativeInformationPrediction("LOCAL",local),new NativeInformationPrediction("RELATIONAL",local+delta)},local+1m+2m*delta);
        })).ToArray();
        var q=new NativeInformationResidualQuery("X/H1/4","A",10*day,.2m,.6m,true,PriorDays:0m,Ridge:0m);
        var fit=NativeInformationResidualCalibration.Predict(rows,q)!;
        check(Math.Abs(fit.Mean-2m)<.000000000001m&&Math.Abs(fit.Intercept-1m)<.000000000001m&&
            Math.Abs(fit.InnovationWeight-2m)<.000000000001m,
            "original-residual calibration recovers known conditional information beyond a binary source winner without an arbitrary weight cap");
        var local=NativeInformationResidualCalibration.Predict(rows,q with {UseInnovation=false})!;
        check(Math.Abs(local.Mean-1.2m)<.000000000001m&&local.InnovationWeight==0m,
            "local recalibration is a distinct matched control for the incremental relational information");
        var future=rows.Select(r=>r with {Id="future/"+r.Id,AvailableAt=q.At,PriceReward=999999m});
        check(JsonSerializer.Serialize(fit)==JsonSerializer.Serialize(NativeInformationResidualCalibration.Predict(rows.Concat(future),q)),
            "future or equal-clock price outcomes cannot alter residual correction at the original decision");
        check(JsonSerializer.Serialize(fit)==JsonSerializer.Serialize(NativeInformationResidualCalibration.Predict(rows.Reverse(),q))&&
            NativeInformationResidualCalibration.Predict(rows,q with {Context="B"}) is null&&fit.PriceInformationOnly&&!fit.ExecutableRewardCertified,
            "reconstruction and context separation preserve causal price calibration without certifying a funded alternative");
    }
}
