using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed class RewardScore
    {
        public int Count,Favorable,FalseFavorable,Missed,Near;
        public decimal GrossMae,NetMae,Brier,FalseFavorableLoss,MissedNet,NearBrier,NearLoss;
        public void Add(NativeOpportunitySourceOutcome row,NativeOpportunityRewardPrediction p)
        {
            decimal g=row.GrossEur/row.RiskEur,n=row.NetEur/row.RiskEur;
            Count++;GrossMae+=Math.Abs(p.GrossMeanR-g);NetMae+=Math.Abs(p.NetMeanR-n);
            decimal b=p.PositiveNetProbability-(n>0m?1m:0m);Brier+=b*b;
            bool favorable=p.GrossMeanR>0m&&p.NetMeanR>0m;
            if(favorable){Favorable++;if(n<=0m){FalseFavorable++;FalseFavorableLoss+=-n;}}
            else if(n>0m){Missed++;MissedNet+=n;}
            if(Math.Abs(p.NetMeanR)<=.1m){Near++;NearBrier+=b*b;if(favorable&&n<0m)NearLoss+=-n;}
        }
    }
    public static int RunRewardDistribution(string inputPath,string outputPath)
    {
        var input=JsonSerializer.Deserialize<PrequentialSourceInput>(File.ReadAllBytes(inputPath),Json)!;
        string domain="AUTHENTIC_OBSERVER/S"+input.Scenario;
        if(input.Study!="OWNER_PREQUENTIAL_MONETARY_SOURCES_1"||input.Scenario is <0 or >2||
            input.Labels.Any(x=>x.Domain!=domain||x.AvailableAt>=input.End)||
            input.Labels.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=input.Labels.Length)
            throw new InvalidDataException("REWARD_DISTRIBUTION_AUTHENTIC_PROVENANCE");
        var model=new NativeOpportunityRewardDistribution(domain);
        var mature=input.Labels.OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        int cursor=0;var forecasts=new List<object>();
        var scores=new Dictionary<(string Phase,long Day,string Symbol),RewardScore>();
        foreach(var row in input.Labels.OrderBy(x=>x.DecisionAt).ThenBy(x=>x.Id,StringComparer.Ordinal))
        {
            while(cursor<mature.Length&&mature[cursor].AvailableAt<row.DecisionAt)model.Observe(mature[cursor++]);
            var p=model.Predict(new(row.Id,row.Symbol,row.Family,row.Side,row.DecisionAt),true);
            if(p is null||row.DecisionAt<input.SelectionFrom)continue;
            string phase=row.DecisionAt<input.EvaluationFrom?"SELECTION":"LATER";
            if(phase=="SELECTION"&&row.AvailableAt>=input.EvaluationFrom)continue;
            if(p.LatestOutcomeAt>=row.DecisionAt)throw new InvalidDataException("REWARD_DISTRIBUTION_FUTURE_OUTCOME");
            var key=(phase,row.DecisionAt/86_400_000L,row.Symbol);
            if(!scores.TryGetValue(key,out var score))scores.Add(key,score=new());
            score.Add(row,p);forecasts.Add(new {Prediction=p,Outcome=row});
        }
        while(cursor<mature.Length)model.Observe(mature[cursor++]);
        var reports=scores.GroupBy(x=>x.Key.Phase).Select(group=>new
        {
            Phase=group.Key,Labels=group.Sum(x=>x.Value.Count),DecisionDays=group.Select(x=>x.Key.Day).Distinct().Count(),
            Favorable=group.Sum(x=>x.Value.Favorable),FalseFavorable=group.Sum(x=>x.Value.FalseFavorable),
            MissedPositive=group.Sum(x=>x.Value.Missed),NearThreshold=group.Sum(x=>x.Value.Near),
            EqualDaySymbolNetMaeR=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.NetMae/x.Value.Count)),
            EqualDaySymbolBrier=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.Brier/x.Value.Count)),
            EqualDaySymbolFalseFavorableLossR=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.FalseFavorableLoss/x.Value.Count)),
            EqualDaySymbolMissedPositiveR=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.MissedNet/x.Value.Count)),
            ThresholdBucketRawLossR=group.Sum(x=>x.Value.NearLoss),
            ThresholdBucketRawBrier=group.Sum(x=>x.Value.Near)>0?
                (decimal?)group.Sum(x=>x.Value.NearBrier)/group.Sum(x=>x.Value.Near):null
        }).OrderBy(x=>x.Phase).ToArray();
        File.WriteAllBytes(outputPath,JsonSerializer.SerializeToUtf8Bytes(new
        {
            Study="OPPORTUNITY_REWARD_DISTRIBUTION_1",input.Scenario,input.SourceSha256,input.OriginalArtifactSha256,
            InputSha256=FactorialFileSha(inputPath),OriginalLabels=input.Labels.Length,
            model.NewlyIssuedPredictions,model.MaturedIssuedPredictions,Reports=reports,
            AdaptiveSourceObjectiveRetuned=false,ProbabilityAndAmplitudeSeparated=true,
            FixedExceptionalNetThresholdR=1m,FixedNearDecisionThresholdR=.1m,
            CausalMaturity=true,EqualDecisionDaySymbolWeighting=true,
            FundedPortfolioEvaluated=false,CloudAutonomousFeedbackDemonstrated=false,
            ExposedDevelopment=true,IndependentConfirmation=false,Orders=0,CloudActivated=false
        },Json));
        using(var file=File.Create(outputPath+".forecasts.json.gz"))
        using(var zip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionLevel.Fastest))
            JsonSerializer.Serialize(zip,forecasts,Json);
        return 0;
    }
}
