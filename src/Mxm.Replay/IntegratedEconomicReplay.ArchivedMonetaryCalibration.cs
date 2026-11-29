using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record ArchivedMonetaryCalibrationInput(string Study,long SelectionFrom,long EvaluationFrom,long End,
        NativeMaturedEconomicOutcome[] Labels,NativeMaturedEconomicOutcome[] Targets);
    sealed class MonetaryCalibrationScore
    {
        public int N,Unknown;
        decimal zeroMse,pooledMse,localMse,pooledBrier,localBrier,actual,pooled,local;
        public void Add(NativeMaturedEconomicOutcome x,NativeCausalMonetaryForecast? forecast)
        {
            if(forecast is null){Unknown++;return;}
            decimal y=x.NetEur/x.RiskEur,win=y>0m?1m:0m;
            decimal a=forecast.FamilyMeanNetR-y,b=forecast.LocalMeanNetR-y;
            decimal pa=forecast.FamilyPositiveFraction-win,pb=forecast.LocalPositiveFraction-win;
            N++;zeroMse+=y*y;pooledMse+=a*a;localMse+=b*b;pooledBrier+=pa*pa;localBrier+=pb*pb;
            actual+=y;pooled+=forecast.FamilyMeanNetR;local+=forecast.LocalMeanNetR;
        }
        decimal? Average(decimal value)=>N==0?null:value/N;
        public object Report()=>new{N,Unknown,ZeroMse=Average(zeroMse),FamilyMse=Average(pooledMse),LocalMse=Average(localMse),
            NeutralBrier=N==0?(decimal?)null:.25m,FamilyBrier=Average(pooledBrier),LocalBrier=Average(localBrier),
            RealizedMeanNetR=Average(actual),FamilyMeanNetR=Average(pooled),LocalMeanNetR=Average(local)};
    }
    public static int RunArchivedMonetaryCalibration(string path,string output)
    {
        var input=JsonSerializer.Deserialize<ArchivedMonetaryCalibrationInput>(File.ReadAllBytes(path),Json)
            ??throw new InvalidDataException("ARCHIVED_MONETARY_CALIBRATION_INPUT");
        if(input.Study!="OWNER_CAUSAL_REALIZED_FAMILY_CALIBRATION_1"||input.SelectionFrom>=input.EvaluationFrom||
            input.EvaluationFrom>=input.End||input.Labels.Any(x=>!NativeCausalMonetaryCalibration.Valid(x)||x.AvailableAt>=input.End)||
            input.Targets.Any(x=>!NativeCausalMonetaryCalibration.Valid(x)||x.AvailableAt>=input.End)||
            input.Labels.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Count()!=input.Labels.Length||
            input.Targets.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Count()!=input.Targets.Length)
            throw new InvalidDataException("ARCHIVED_MONETARY_CALIBRATION_CAUSAL_BINDING");
        var labels=input.Labels.OrderBy(x=>x.AvailableAt).ThenBy(x=>x.PositionId,StringComparer.Ordinal).ToArray();
        var model=new NativeCausalMonetaryCalibration();int cursor=0;
        var scores=new Dictionary<(string Axis,string Key),MonetaryCalibrationScore>();
        void Add(string axis,string key,NativeMaturedEconomicOutcome x,NativeCausalMonetaryForecast? value)
        {
            if(!scores.TryGetValue((axis,key),out var score))scores.Add((axis,key),score=new());
            score.Add(x,value);
        }
        foreach(var x in input.Targets.OrderBy(x=>x.DecisionAt).ThenBy(x=>x.PositionId,StringComparer.Ordinal))
        {
            while(cursor<labels.Length&&labels[cursor].AvailableAt<x.DecisionAt)model.Observe(labels[cursor++]);
            var forecast=model.Estimate(x.Symbol,x.Family,x.Side,x.DecisionAt);
            string period=x.DecisionAt<input.SelectionFrom?"INITIAL_MATURATION":x.DecisionAt<input.EvaluationFrom?"SELECTION":"LATER_EXPOSED";
            Add("POPULATION",x.Population,x,forecast);
            Add("POPULATION_PERIOD",x.Population+"/"+period,x,forecast);
            Add("POPULATION_FAMILY",x.Population+"/"+x.Family,x,forecast);
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{input.Study,TrainingLabels=input.Labels.Length,Targets=input.Targets.Length,
            Reports=scores.OrderBy(x=>x.Key.Axis).ThenBy(x=>x.Key.Key).Select(x=>new{x.Key.Axis,x.Key.Key,Metrics=x.Value.Report()}),
            Scope="PREQUENTIAL_STRICT_AVAILABLE_BEFORE_DECISION; ISOLATED_LABELS_NOT_FUNDED_COUNTERFACTUALS; NO_INDEPENDENCE_CLAIM",
            Orders=0,CloudActivated=false,IndependentConfirmation=false},Json));
        return 0;
    }
}
