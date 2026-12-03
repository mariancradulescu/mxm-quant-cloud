using System.Text.Json;
using Mxm.Core;

internal static class NativeOriginalFeedbackStabilityChecks
{
    const long Day=86_400_000L;
    internal sealed record Point(int Day,decimal BiasR,decimal CorrectionR,decimal EffectiveErrorR,
        decimal RawErrorR,decimal RebasedResidualR,decimal IncrementalRawMeanR);
    static Point[] Sequence(string basis,int days,int lookback=0,int changeAt=0,bool movingRaw=false,
        decimal priorDays=0m,int minimumDays=1)
    {
        var learner=new NativeOriginalForecastFeedback();
        var memory=new NativeOriginalDecisionMemory();
        var options=new NativeOriginalFeedbackOptions(lookback,minimumDays,priorDays,ErrorBasis:basis);
        var points=new List<Point>();decimal sum=0m;
        for(int i=1;i<=days;i++)
        {
            long at=i*Day+1;decimal risk=1m+i%3,bias=changeAt>0&&i>=changeAt?-1m:1m;
            decimal baseR=movingRaw?5m+i/100m:5m;
            var raw=new NativeEurPayoff(10,5,baseR*risk,(baseR-1m)*risk,(baseR-2m)*risk,(baseR-3m)*risk,
                .6m,-risk,10m*risk){LatestEligibleObservationAt=at-1};
            var used=learner.Adjust(raw,"STABILITY/S0/NEW_EPOCH","X","F",1,"FILL",at,risk,.1m,null,options);
            var receipt=memory.Append(new("STABILITY/S0/NEW_EPOCH","op"+i,"ep"+i,at,"X","F",1,"FILL","FILLED",
                1m,risk,.1m,0m,null,new string('a',64),at-1,NativeOriginalPrediction.From(used),null));
            var outcome=new NativeOriginalFundedOutcome("STABILITY/S0/NEW_EPOCH","ep"+i,"X","F",1,at,at+1,at+2,1m,risk,
                raw.GrossMeanEur+bias*risk,raw.NetMeanEur+bias*risk,true,"SYNTHETIC_SUCCESSIVE_LABEL");
            var error=NativeOriginalDecisionMemory.Score(receipt,outcome);var d=error.Decomposition!;
            decimal rebased=(error.NetErrorEur!.Value+d.AppliedNetShiftEur!.Value)/risk;
            sum+=rebased;
            points.Add(new(i,bias,(used.NetMeanEur-raw.NetMeanEur)/risk,error.NetErrorEur.Value/risk,
                d.RawNetErrorEur!.Value/risk,rebased,sum/i));
            learner.Observe(receipt,outcome);
        }
        return points.ToArray();
    }
    internal sealed record ProbabilityPoint(int Day,decimal Raw,decimal Used,decimal Actual,decimal RawError,decimal EffectiveError);
    static ProbabilityPoint[] ProbabilitySequence(string basis,bool reverse=false)
    {
        var learner=new NativeOriginalForecastFeedback();var points=new List<ProbabilityPoint>();
        for(int i=1;i<=120;i++)
        {
            long at=i*Day+1;decimal actual=reverse&&i>=61?0m:1m;
            var raw=new NativeEurPayoff(10,5,2m,1m,1m,0m,.25m,-1m,3m);
            var used=learner.Adjust(raw,"PROBABILITY/S0","X","F",1,"FILL",at,1m,.1m,null,
                new(LookbackDays:7,MinimumDays:1,PriorDays:0m,AdjustGross:false,AdjustNet:false,
                    AdjustProbability:true,ErrorBasis:basis));
            var receipt=new NativeOriginalDecisionMemory().Append(new("PROBABILITY/S0","op"+i,"ep"+i,at,"X","F",1,
                "FILL","FILLED",1m,1m,.1m,0m,null,new string('a',64),at-1,NativeOriginalPrediction.From(used),null));
            var outcome=new NativeOriginalFundedOutcome("PROBABILITY/S0","ep"+i,"X","F",1,at,at+1,at+2,1m,1m,
                actual==1m?2m:-1m,actual==1m?1m:-2m,true,"SYNTHETIC_PROBABILITY_SEQUENCE");
            var error=NativeOriginalDecisionMemory.Score(receipt,outcome);
            points.Add(new(i,.25m,used.ObservedPositiveNetFraction,actual,error.Decomposition!.RawProbabilityError!.Value,
                error.ProbabilityError!.Value));
            learner.Observe(receipt,outcome);
        }
        return points.ToArray();
    }
    internal static object Evidence()
    {
        var legacy=Sequence("EFFECTIVE_RESIDUAL_V1",120);
        var raw=Sequence("RAW_BASELINE_V2",120);
        var changed=Sequence("RAW_BASELINE_V2",120,7,61);
        var moving=Sequence("RAW_BASELINE_V2",120,movingRaw:true);
        object Describe(Point[] p)=>new {Last=p[^1],LateMaeR=p.TakeLast(30).Average(x=>Math.Abs(x.EffectiveErrorR)),
            MaximumRebaseIdentityErrorR=p.Max(x=>Math.Abs(x.RawErrorR-x.RebasedResidualR)),Points=p};
        return new {Study="ORIGINAL_FEEDBACK_SUCCESSIVE_STABILITY_1",Synthetic=true,IndependentConfirmation=false,
            Legacy=Describe(legacy),RawBaseline=Describe(raw),ChangedConditions=Describe(changed),ChangingRawEstimator=Describe(moving),
            RegularizedV1=Describe(Sequence("EFFECTIVE_RESIDUAL_V1",360,30,priorDays:5m,minimumDays:5)),
            RegularizedV2=Describe(Sequence("RAW_BASELINE_V2",360,30,priorDays:5m,minimumDays:5)),
            ProbabilityV2=ProbabilitySequence("RAW_BASELINE_V2"),ProbabilityReversalV2=ProbabilitySequence("RAW_BASELINE_V2",true),
            Orders=0,CloudActivated=false};
    }
    internal static void Run(Action<bool,string> check)
    {
        var legacy=Sequence("EFFECTIVE_RESIDUAL_V1",120);
        var corrected=Sequence("RAW_BASELINE_V2",120);
        check(legacy.TakeLast(30).All(x=>Math.Abs(x.CorrectionR-.5m)<.000001m),
            "successive V1 effective residual overwrite converges to half the persistent raw bias in the controlled fixture");
        check(corrected.Skip(1).All(x=>x.CorrectionR==1m&&x.EffectiveErrorR==0m&&x.RawErrorR==1m),
            "V2 raw-baseline recomputation preserves an already correct full correction across successive decisions");
        check(corrected.All(x=>x.RawErrorR==x.RebasedResidualR&&x.IncrementalRawMeanR==1m),
            "incremental residual plus actually applied shift equals batch raw error with changing stage risks");
        var drift=Sequence("RAW_BASELINE_V2",120,7,61);
        check(drift.Where(x=>x.Day>=68).All(x=>x.CorrectionR==-1m&&x.EffectiveErrorR==0m),
            "V2 reverses correction after mature evidence changes sign without future labels or calendar loss filters");
        check(Sequence("RAW_BASELINE_V2",120,movingRaw:true).Skip(1).All(x=>x.EffectiveErrorR==0m),
            "changing the underlying raw estimator does not turn its existing correction into the next raw bias");
        check(Sequence("RAW_BASELINE_V2",360,30,priorDays:5m,minimumDays:5).TakeLast(30)
                .All(x=>Math.Abs(x.CorrectionR-30m/35m)<.000000000001m),
            "registered thirty-day support and five-day regularization preserve the expected V2 shrinkage instead of halving learned corrections");
        check(Sequence("EFFECTIVE_RESIDUAL_V1",360,30,priorDays:5m,minimumDays:5).TakeLast(30)
                .All(x=>Math.Abs(x.CorrectionR-30m/65m)<.00001m),
            "the original residual-overwrite attenuation is also reproduced under the registered support and regularization");
        check(ProbabilitySequence("RAW_BASELINE_V2").Skip(1).All(x=>x.Used==1m&&x.EffectiveError==0m&&x.RawError==.75m),
            "successive probability calibration preserves an already corrected probability at the boundary");
        check(ProbabilitySequence("RAW_BASELINE_V2",true).Where(x=>x.Day>=68).All(x=>x.Used==0m&&x.EffectiveError==0m),
            "mature probability evidence can reverse a previously corrected positive prediction without future labels");
        Console.WriteLine("MXM_ORIGINAL_FEEDBACK_SUCCESSIVE_STABILITY "+JsonSerializer.Serialize(Evidence()));
    }
}
