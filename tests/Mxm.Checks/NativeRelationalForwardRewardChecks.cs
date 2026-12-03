using Mxm.Core;
internal static class NativeRelationalForwardRewardChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L,h=3_600_000L;
        var rows=Enumerable.Range(1,8).SelectMany(d=>Enumerable.Range(0,8).Select(i=>
        {
            decimal local=i%3-1,leader=i%2==0?1m:-1m;long at=d*day+i*h;
            return new NativeRelationalRewardLabel(d+"/"+i,"SYNTHETIC_PAIR",at,at+h,h,0,local,leader,2m+3m*local+4m*leader);
        })).ToArray();
        var q=new NativeRelationalRewardQuery("SYNTHETIC_PAIR",10*day,h,0,.2m,-.4m,true,Ridge:0m);
        var fit=NativeRelationalForwardReward.Predict(rows,q)!;
        check(Math.Abs(fit.Mean-1m)<.000000000001m&&fit.Days==8&&fit.Labels==64,
            "causal relational reward reconstruction recovers a known lead/local relationship from prior mature days");
        var future=rows.Select(x=>x with {Id="future/"+x.Id,AvailableAt=q.At,Reward=999999m});
        check(NativeRelationalForwardReward.Predict(rows.Concat(future),q)!.Mean==fit.Mean,
            "equal-clock or future relational outcomes cannot alter the historical present forecast");
        check(NativeRelationalForwardReward.Predict(rows.Reverse(),q)!.Mean==fit.Mean&&
            NativeRelationalForwardReward.Predict(rows,q)!.Mean==fit.Mean,
            "a fresh relational model rebuilds deterministically without any previous process memory");
        check(NativeRelationalForwardReward.Predict(rows,q with {EntryDelayBars=1}) is null&&fit.PriceInformationOnly&&!fit.ExecutableRewardCertified,
            "horizons and entry-delay targets remain distinct and price forecasts never certify captured NET reward");
    }
}
