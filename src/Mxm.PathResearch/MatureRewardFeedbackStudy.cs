using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;
using F=Mxm.Core.NativeMatureRewardFeedback;

internal static class MatureRewardFeedbackStudy
{
    const string Study="OWNER_MATURE_REWARD_FEEDBACK_1";
    record Episode(string Id,string Symbol,string Family,int Side,long DecisionAt,long FillAt,long ClosedAt,long AvailableAt,
        decimal AdmissionRisk,decimal FillRisk,decimal GrossEur,decimal NetEur,bool Complete);
    record Intent(string Symbol,string Family,int Side,long At,bool Filled);
    record Book(string Name,Episode[] Episodes,Intent[] Intents,int ClosedOriginal);
    record Scenario(int Stress,F.Outcome[] Observer,Book[] Books,long LaterFrom);
    record Input(string Study,Scenario[] Scenarios);
    sealed class Score
    {
        int eligible,supported,active,basePositive,adaptivePositive,baseFalsePositive,adaptiveFalsePositive;
        decimal baseGross,adaptGross,baseNet,adaptNet,baseBrier,adaptBrier,baseBias,adaptBias,weight;
        decimal actualNet,basePositiveNet,adaptivePositiveNet,baseFalseNet,adaptiveFalseNet;
        internal void Add(Episode e,F.Forecast? f,decimal risk)
        {
            eligible++;if(f is null)return;
            supported++;if(f.FeedbackWeight>0m)active++;
            weight+=f.FeedbackWeight;actualNet+=e.NetEur;
            var a=f.Baseline;var b=f.Adaptive;
            baseGross+=Math.Abs(a.GrossR*risk-e.GrossEur);adaptGross+=Math.Abs(b.GrossR*risk-e.GrossEur);
            baseNet+=Math.Abs(a.NetR*risk-e.NetEur);adaptNet+=Math.Abs(b.NetR*risk-e.NetEur);
            baseBias+=a.NetR*risk-e.NetEur;adaptBias+=b.NetR*risk-e.NetEur;
            decimal y=e.NetEur>0m?1m:0m;
            baseBrier+=(a.Positive-y)*(a.Positive-y);adaptBrier+=(b.Positive-y)*(b.Positive-y);
            if(a.NetR>0m){basePositive++;basePositiveNet+=e.NetEur;if(e.NetEur<0m){baseFalsePositive++;baseFalseNet+=e.NetEur;}}
            if(b.NetR>0m){adaptivePositive++;adaptivePositiveNet+=e.NetEur;if(e.NetEur<0m){adaptiveFalsePositive++;adaptiveFalseNet+=e.NetEur;}}
        }
        internal object Report()=>new{Eligible=eligible,Supported=supported,FeedbackActive=active,
            BaselineGrossAbsoluteErrorSumEur=baseGross,AdaptiveGrossAbsoluteErrorSumEur=adaptGross,
            BaselineNetAbsoluteErrorSumEur=baseNet,AdaptiveNetAbsoluteErrorSumEur=adaptNet,
            BaselineNetMaeEur=supported==0?(decimal?)null:baseNet/supported,
            AdaptiveNetMaeEur=supported==0?(decimal?)null:adaptNet/supported,
            BaselineNetBiasEur=supported==0?(decimal?)null:baseBias/supported,
            AdaptiveNetBiasEur=supported==0?(decimal?)null:adaptBias/supported,
            BaselinePositiveNetBrier=supported==0?(decimal?)null:baseBrier/supported,
            AdaptivePositiveNetBrier=supported==0?(decimal?)null:adaptBrier/supported,
            BaselinePredictedPositive=basePositive,AdaptivePredictedPositive=adaptivePositive,
            BaselineAdverseAcceptedProxy=baseFalsePositive,AdaptiveAdverseAcceptedProxy=adaptiveFalsePositive,
            ObservedNetEur=actualNet,BaselinePositiveSubsetActualNetEur=basePositiveNet,
            AdaptivePositiveSubsetActualNetEur=adaptivePositiveNet,BaselineAdverseSubsetNetEur=baseFalseNet,
            AdaptiveAdverseSubsetNetEur=adaptiveFalseNet,
            MeanFeedbackWeight=supported==0?(decimal?)null:weight/supported};
    }
    static object Evaluate(Scenario scenario,Book book)
    {
        var complete=book.Episodes.Where(e=>e.Complete).ToArray();
        if(book.Episodes.Length!=book.ClosedOriginal||book.Episodes.Select(e=>e.Id).Distinct().Count()!=book.ClosedOriginal||
            complete.Any(e=>e.AdmissionRisk<=0m||e.FillRisk<=0m||e.Side is not (1 or -1)||
                e.DecisionAt>e.FillAt||e.FillAt>e.ClosedAt||e.ClosedAt>e.AvailableAt))
            throw new InvalidDataException("MATURE_REWARD_BOOK_EPISODES");
        var intents=book.Intents.ToDictionary(x=>(x.Symbol,x.Family,x.Side,x.At));
        if(complete.Any(e=>!intents.TryGetValue((e.Symbol,e.Family,e.Side,e.DecisionAt),out var a)||!a.Filled))
            throw new InvalidDataException("MATURE_REWARD_INTENT_PARITY");
        var stages=new List<object>();
        foreach(string stage in new[]{"ADMISSION","FILL"})
        {
            var feedback=new List<F.Error>();
            var scores=new Dictionary<(string Phase,string Family,string Symbol,int Side),Score>();
            Score Get(string phase,string family,string symbol,int side)
            {
                if(!scores.TryGetValue((phase,family,symbol,side),out var s))
                    scores.Add((phase,family,symbol,side),s=new());
                return s;
            }
            // Only completed known-path episodes can be scored. This is
            // conditional on actual fills, not an alternative funded book.
            foreach(var e in complete.OrderBy(e=>stage=="ADMISSION"?e.DecisionAt:e.FillAt).ThenBy(e=>e.Id,StringComparer.Ordinal))
            {
                long at=stage=="ADMISSION"?e.DecisionAt:e.FillAt;
                decimal risk=stage=="ADMISSION"?e.AdmissionRisk:e.FillRisk;
                var forecast=F.Predict(scenario.Observer,feedback,e.Symbol,e.Family,e.Side,stage,at);
                string phase=at<scenario.LaterFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                foreach(string p in new[]{"ALL",phase})
                {
                    Get(p,"ALL","ALL",0).Add(e,forecast,risk);
                    Get(p,e.Family,e.Symbol,e.Side).Add(e,forecast,risk);
                }
                // Error is bound to the forecast made at the earlier stage.
                // Its actual outcome cannot enter Predict until availability.
                if(forecast is not null)
                {
                    var b=forecast.Baseline;
                    feedback.Add(new(e.Id,e.Symbol,e.Family,e.Side,stage,at,e.ClosedAt,e.AvailableAt,
                        e.GrossEur/risk-b.GrossR,e.NetEur/risk-b.NetR,(e.NetEur>0m?1m:0m)-b.Positive));
                }
            }
            stages.Add(new{Stage=stage,FeedbackRows=feedback.Count,
                Scores=scores.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Family).ThenBy(x=>x.Key.Symbol).ThenBy(x=>x.Key.Side)
                    .Select(x=>new{x.Key.Phase,x.Key.Family,x.Key.Symbol,x.Key.Side,Metrics=x.Value.Report()})});
        }
        var observed=scenario.Observer.GroupBy(o=>
        {
            bool admitted=intents.TryGetValue((o.Symbol,o.Family,o.Side,o.At),out var a);
            return (o.Family,Match:!admitted?"NO_SAME_KEY_ADMISSION":a!.Filled?"SAME_KEY_FILLED":"SAME_KEY_UNFILLED");
        }).Select(g=>new{g.Key.Family,g.Key.Match,Observations=g.Count(),Positive=g.Count(x=>x.NetR>0m),
            Negative=g.Count(x=>x.NetR<0m),MeanIsolatedNetR=g.Average(x=>x.NetR)});
        return new{Book=book.Name,OriginalClosed=book.ClosedOriginal,CompleteScorable=complete.Length,
            ExcludedIncomplete=book.ClosedOriginal-complete.Length,Stages=stages,
            IsolatedObserverKeyAttribution=observed,ObserverOutcomesAreNotCounterfactualFeasibleTrades=true};
    }
    public static int Run(string input,string output)
    {
        var data=JsonSerializer.Deserialize<Input>(File.ReadAllBytes(input),new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString})!;
        if(data.Study!=Study||!data.Scenarios.Select(x=>x.Stress).OrderBy(x=>x).SequenceEqual(new[]{0,1,2}))
            throw new InvalidDataException("MATURE_REWARD_INPUT");
        var result=new List<object>();
        foreach(var scenario in data.Scenarios)
        {
            F.Validate(scenario.Observer);
            if(!scenario.Books.Select(x=>x.Name).OrderBy(x=>x).SequenceEqual(new[]{"BOTH","SOFT_ALL","SOFT_FAST"}))
                throw new InvalidDataException("MATURE_REWARD_BOOK_SET");
            result.Add(new{scenario.Stress,ObserverLabels=scenario.Observer.Length,Books=scenario.Books.Select(b=>Evaluate(scenario,b)).ToArray()});
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study,Scenarios=result,LookbackDays=30,
            MinimumDays=5,PriorDays=5,OutcomeAvailableStrictlyBeforeDecision=true,
            DistinctStageFeedback=true,ObserverAndFundedOutcomesSeparate=true,OriginalForecastsNotAvailable=true,
            ReconstructedExperimentalBaseline=true,PortfolioEvaluated=false,ManagementFeedbackEvaluated=false,
            OriginalPoliciesReplayed=0,Orders=0,CloudActivated=false,IndependentConfirmationCertified=false}));
        return 0;
    }
}
