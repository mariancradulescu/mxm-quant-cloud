using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record PrequentialSourceInput(string Study,int Scenario,string SourceSha256,
        string OriginalArtifactSha256,long SelectionFrom,long EvaluationFrom,long End,
        NativeOpportunitySourceOutcome[] Labels,NativeOpportunitySourceOptions? Options=null);
    sealed class PrequentialSourceScore
    {
        public int Count,Active;
        public decimal GrossMae,NetMae,Regret,ActiveGross,ActiveNet;
        public void Add(NativeOpportunitySourceOutcome row,NativeEurPayoff forecast)
        {
            Count++;decimal g=row.GrossEur/row.RiskEur,n=row.NetEur/row.RiskEur;
            GrossMae+=Math.Abs(forecast.GrossMeanEur-g);NetMae+=Math.Abs(forecast.NetMeanEur-n);
            if(forecast.GrossMeanEur>0m&&forecast.NetMeanEur>0m)
            {Active++;ActiveGross+=g;ActiveNet+=n;Regret+=Math.Max(0m,-n);}
            else Regret+=Math.Max(0m,n);
        }
    }
    public static int RunPrequentialSources(string inputPath,string outputPath)
    {
        var input=JsonSerializer.Deserialize<PrequentialSourceInput>(File.ReadAllBytes(inputPath),Json)!;
        string domain="AUTHENTIC_OBSERVER/S"+input.Scenario;
        if(input.Study!="OWNER_PREQUENTIAL_MONETARY_SOURCES_1"||input.Scenario is <0 or >2||
            !(input.SelectionFrom<input.EvaluationFrom&&input.EvaluationFrom<input.End)||
            input.Labels.Any(x=>x.Domain!=domain||x.AvailableAt>=input.End)||
            input.Labels.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=input.Labels.Length)
            throw new InvalidDataException("PREQUENTIAL_AUTHENTIC_INPUT_IDENTITY");
        var model=new NativePrequentialOpportunitySources(domain,input.Options);
        var mature=input.Labels.OrderBy(x=>x.AvailableAt).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        var scores=new Dictionary<(string Phase,string Model,long Day,string Symbol),PrequentialSourceScore>();
        var selected=new Dictionary<(string Phase,string Source),int>();int cursor=0,supported=0;
        var choices=new List<object>();
        foreach(var row in input.Labels.OrderBy(x=>x.DecisionAt).ThenBy(x=>x.Id,StringComparer.Ordinal))
        {
            while(cursor<mature.Length&&mature[cursor].AvailableAt<row.DecisionAt)model.Observe(mature[cursor++]);
            var prediction=model.Predict(new(row.Id,row.Symbol,row.Family,row.Side,row.DecisionAt),true);
            if(prediction is null||row.DecisionAt<input.SelectionFrom)continue;
            string phase=row.DecisionAt<input.EvaluationFrom?"SELECTION":"LATER";
            if(phase=="SELECTION"&&row.AvailableAt>=input.EvaluationFrom)continue;
            supported++;
            foreach(var (name,forecast) in new[]{("BASELINE",prediction.Baseline),("ADAPTIVE",prediction.Adaptive)})
            {
                if(forecast.LatestFeedbackAt>=row.DecisionAt||forecast.Payoff.LatestEligibleObservationAt>=row.DecisionAt)
                    throw new InvalidDataException("PREQUENTIAL_ACTUAL_FUTURE_FEEDBACK");
                var key=(phase,name,row.DecisionAt/86_400_000L,row.Symbol);
                if(!scores.TryGetValue(key,out var score))scores.Add(key,score=new());
                score.Add(row,forecast.Payoff);
            }
            var k=(phase,prediction.Adaptive.Source);selected[k]=selected.GetValueOrDefault(k)+1;
            choices.Add(new{row.Id,row.DecisionAt,row.AvailableAt,row.Symbol,row.Family,row.Side,
                Baseline=prediction.Baseline,Adaptive=prediction.Adaptive});
        }
        var reports=scores.GroupBy(x=>(x.Key.Phase,x.Key.Model)).Select(group=>
        {
            var days=group.GroupBy(x=>x.Key.Day).Select(day=>new
            {
                GrossMae=day.Average(x=>x.Value.GrossMae/x.Value.Count),NetMae=day.Average(x=>x.Value.NetMae/x.Value.Count),
                Regret=day.Average(x=>x.Value.Regret/x.Value.Count),ActiveGross=day.Average(x=>x.Value.ActiveGross/x.Value.Count),
                ActiveNet=day.Average(x=>x.Value.ActiveNet/x.Value.Count)
            }).ToArray();
            return new {group.Key.Phase,group.Key.Model,Labels=group.Sum(x=>x.Value.Count),Days=days.Length,
                Active=group.Sum(x=>x.Value.Active),GrossMaeR=days.Average(x=>x.GrossMae),NetMaeR=days.Average(x=>x.NetMae),
                NetRegretR=days.Average(x=>x.Regret),ActiveGrossPerOpportunityR=days.Average(x=>x.ActiveGross),
                ActiveNetPerOpportunityR=days.Average(x=>x.ActiveNet)};
        }).OrderBy(x=>x.Phase).ThenBy(x=>x.Model).ToArray();
        File.WriteAllBytes(outputPath,JsonSerializer.SerializeToUtf8Bytes(new
        {
            input.Study,input.Scenario,input.SourceSha256,input.OriginalArtifactSha256,
            InputSha256=FactorialFileSha(inputPath),OriginalLabels=input.Labels.Length,MatchedLabels=supported,
            Options=input.Options??new NativeOpportunitySourceOptions(),Reports=reports,
            Selected=selected.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Source).Select(x=>new{x.Key.Phase,x.Key.Source,Count=x.Value}),
            Loss=(input.Options??new()).Objective,Weighting="EQUAL_DECISION_DAY_AND_SYMBOL_WITHIN_DAY",
            StrictMaturityBeforeDecision=true,ReconstructedPrequentialForecasts=true,OriginalHistoricalForecastsRewritten=false,
            ExposedDevelopment=true,ObserverLabelsAreActualFills=false,PortfolioEvaluated=false,
            OriginalPoliciesReplayed=0,Orders=0,CloudActivated=false,IndependentConfirmation=false
        },Json));
        using(var file=File.Create(outputPath+".choices.json.gz"))
        using(var zip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionLevel.Fastest))
            JsonSerializer.Serialize(zip,choices,Json);
        return 0;
    }
}
