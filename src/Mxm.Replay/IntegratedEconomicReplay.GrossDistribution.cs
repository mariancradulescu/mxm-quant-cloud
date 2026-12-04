using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed class GrossDiagnosticScore
    {
        public int Count,MeanPositive,ProbabilityMajority,MeanWrong,MajorityWrong,PositiveGross,PositiveNet;
        public decimal Brier,MeanSelectedGrossR,MeanSelectedNetR,MajoritySelectedGrossR,MajoritySelectedNetR;
        public void Add(NativeOpportunitySourceOutcome row,NativeGrossRewardDiagnostics g)
        {
            decimal gross=row.GrossEur/row.RiskEur,net=row.NetEur/row.RiskEur;
            bool realized=gross>0m,mean=g.GrossMeanR>0m,majority=g.GrossPositiveProbability>.5m;
            Count++;if(realized)PositiveGross++;if(net>0m)PositiveNet++;
            decimal error=g.GrossPositiveProbability-(realized?1m:0m);Brier+=error*error;
            if(mean){MeanPositive++;MeanSelectedGrossR+=gross;MeanSelectedNetR+=net;}
            if(majority){ProbabilityMajority++;MajoritySelectedGrossR+=gross;MajoritySelectedNetR+=net;}
            if(mean!=realized)MeanWrong++;if(majority!=realized)MajorityWrong++;
        }
    }

    // New exposed-development diagnostic. Original study and serialized trace
    // remain unchanged; no financed trade or admission policy is inferred.
    public static int RunGrossDistribution(string inputPath,string outputPath)
    {
        var input=JsonSerializer.Deserialize<PrequentialSourceInput>(File.ReadAllBytes(inputPath),Json)!;
        string domain="AUTHENTIC_OBSERVER/S"+input.Scenario;
        if(input.Study!="OWNER_PREQUENTIAL_MONETARY_SOURCES_1"||input.Scenario is <0 or >2||
            input.Labels.Any(x=>x.Domain!=domain||x.AvailableAt>=input.End)||
            input.Labels.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=input.Labels.Length)
            throw new InvalidDataException("GROSS_DISTRIBUTION_AUTHENTIC_PROVENANCE");
        var model=new NativeOpportunityRewardDistribution(domain);
        var mature=input.Labels.OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        int cursor=0;var forecasts=new List<object>();
        var scores=new Dictionary<(string Phase,long Day,string Symbol),GrossDiagnosticScore>();
        foreach(var row in input.Labels.OrderBy(x=>x.DecisionAt).ThenBy(x=>x.Id,StringComparer.Ordinal))
        {
            while(cursor<mature.Length&&mature[cursor].AvailableAt<row.DecisionAt)model.Observe(mature[cursor++]);
            var p=model.PredictWithGross(new(row.Id,row.Symbol,row.Family,row.Side,row.DecisionAt),out var g,true);
            if(p is null||g is null||row.DecisionAt<input.SelectionFrom)continue;
            string phase=row.DecisionAt<input.EvaluationFrom?"SELECTION":"LATER";
            if(phase=="SELECTION"&&row.AvailableAt>=input.EvaluationFrom)continue;
            if(g.LatestOutcomeAt>=row.DecisionAt)throw new InvalidDataException("GROSS_DISTRIBUTION_FUTURE_OUTCOME");
            var key=(phase,row.DecisionAt/86_400_000L,row.Symbol);
            if(!scores.TryGetValue(key,out var score))scores.Add(key,score=new());
            score.Add(row,g);forecasts.Add(new {Prediction=g,Outcome=row});
        }
        while(cursor<mature.Length)model.Observe(mature[cursor++]);
        var reports=scores.GroupBy(x=>x.Key.Phase).Select(group=>new
        {
            Phase=group.Key,Labels=group.Sum(x=>x.Value.Count),DecisionDays=group.Select(x=>x.Key.Day).Distinct().Count(),
            PositiveGross=group.Sum(x=>x.Value.PositiveGross),PositiveNet=group.Sum(x=>x.Value.PositiveNet),
            MeanPositive=group.Sum(x=>x.Value.MeanPositive),ProbabilityMajority=group.Sum(x=>x.Value.ProbabilityMajority),
            EqualDaySymbolGrossBrier=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.Brier/x.Value.Count)),
            EqualDaySymbolMeanSignError=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>(decimal)x.Value.MeanWrong/x.Value.Count)),
            EqualDaySymbolMajoritySignError=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>(decimal)x.Value.MajorityWrong/x.Value.Count)),
            EqualDaySymbolMeanSelectedGrossR=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.MeanSelectedGrossR/x.Value.Count)),
            EqualDaySymbolMeanSelectedNetR=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.MeanSelectedNetR/x.Value.Count)),
            EqualDaySymbolMajoritySelectedGrossR=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.MajoritySelectedGrossR/x.Value.Count)),
            EqualDaySymbolMajoritySelectedNetR=group.GroupBy(x=>x.Key.Day).Average(day=>day.Average(x=>x.Value.MajoritySelectedNetR/x.Value.Count))
        }).OrderBy(x=>x.Phase).ToArray();
        File.WriteAllBytes(outputPath,JsonSerializer.SerializeToUtf8Bytes(new
        {
            Study="OPPORTUNITY_GROSS_DISTRIBUTION_1",input.Scenario,input.SourceSha256,input.OriginalArtifactSha256,
            InputSha256=FactorialFileSha(inputPath),OriginalLabels=input.Labels.Length,
            model.NewlyIssuedPredictions,model.MaturedIssuedPredictions,Reports=reports,
            FixedDiagnosticProbabilityThreshold=.5m,EqualDecisionDaySymbolWeighting=true,CausalMaturity=true,
            SelectedReturnsAreObserverRPerAllScoredLabelsIncludingUnselectedAsZero=true,
            FundedPortfolioEvaluated=false,NewMarketInformationAdded=false,IndependentConfirmation=false,
            Orders=0,CloudActivated=false,Promoted=false
        },Json));
        using(var file=File.Create(outputPath+".forecasts.json.gz"))
        using(var zip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionLevel.Fastest))
            JsonSerializer.Serialize(zip,forecasts,Json);
        return 0;
    }
}
