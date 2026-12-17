using System.Text.Json;
using Mxm.Core;
internal static class NativeCausalInformationValueChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L;
        var history=Enumerable.Range(1,16).SelectMany(d=>Enumerable.Range(1,4).Select(i=>
            new NativeMatchedInformationObservation(d+"/"+i,"X/H1/4","REGIME_A",d*day+i,d*day+i+100,
                new[]{new NativeInformationPrediction("LOCAL",1m),new NativeInformationPrediction("LEADER",-1m)},d<=10?1m:-2m))).ToArray();
        var q=new NativeInformationValueQuery("X/H1/4","REGIME_A",17*day,new[]{"LOCAL","LEADER"},LookbackDays:5);
        var choice=NativeCausalInformationValue.Select(history,q);
        check(choice.Selected=="LEADER"&&choice.LatestAvailableAt<q.At&&choice.PriceInformationOnly&&!choice.ExecutableRewardCertified,
            "mature recent matched price evidence can reject a formerly useful local source after deterioration without claiming funded NET");
        var future=history.Select(r=>r with {Id="future/"+r.Id,AvailableAt=q.At,PriceReward=999999m});
        check(JsonSerializer.Serialize(choice)==JsonSerializer.Serialize(NativeCausalInformationValue.Select(history.Concat(future),q)),
            "equal-clock or future labels cannot choose a favorable information source");
        check(JsonSerializer.Serialize(choice)==JsonSerializer.Serialize(NativeCausalInformationValue.Select(history.Reverse(),q)),
            "information selection rebuilds exactly from authentic ordered source observations without previous local state");
        check(NativeCausalInformationValue.Select(history,q with {Domain="OTHER/H1/4"}).Selected=="LOCAL"&&
            NativeCausalInformationValue.Select(history,q with {Context="REGIME_B"}).Labels==0,
            "instrument horizon and regime evidence cannot leak into an unsupported selection domain");
        var redundant=history.Select(r=>r with {Predictions=new[]{new NativeInformationPrediction("LOCAL",1m),new NativeInformationPrediction("LEADER",1m)}});
        check(NativeCausalInformationValue.Select(redundant,q).Selected=="LOCAL","identical redundant forecasts preserve the original baseline");
        var robust=NativeCausalInformationValue.SelectStableMarginal(history,q);
        check(robust.Choice.Selected=="LEADER"&&robust.Sensitivities.Single(x=>x.Id=="LEADER").StablePositive,
            "stable marginal price advantage survives removal of any mature origin day");
        var oneDay=history.Select(r=>r with {PriceReward=r.At/day==16?-100m:1m});
        check(NativeCausalInformationValue.Select(oneDay,q).Selected=="LEADER"&&
            NativeCausalInformationValue.SelectStableMarginal(oneDay,q).Choice.Selected=="LOCAL",
            "one dominant day cannot masquerade as stable marginal information");
        check(JsonSerializer.Serialize(robust)==JsonSerializer.Serialize(NativeCausalInformationValue.SelectStableMarginal(history.Concat(future).Reverse(),q)),
            "stable marginal research rebuilds under order permutation and ignores unavailable outcomes");
        check(NativeCausalInformationValue.SelectStableMarginal(redundant,q).Choice.Selected=="LOCAL",
            "redundant sources cannot win stable marginal research");
        bool rejected=false;try{NativeCausalInformationValue.Select(history.Concat(history),q);}catch(ArgumentException){rejected=true;}
        check(rejected,"duplicate origins cannot manufacture extra support or policy-selected information value");
    }
}
