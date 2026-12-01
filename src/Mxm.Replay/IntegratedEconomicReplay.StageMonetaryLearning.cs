using System.Text.Json;
using Mxm.Core;
using Stage = Mxm.Core.NativeStageMonetaryLearning.Stage;

internal static partial class IntegratedEconomicReplay
{
    sealed record StageLearningInput(string Study,int Scenario,long SelectionFrom,long EvaluationFrom,long End,
        NativeMaturedEconomicOutcome[] Labels,NativeStageMonetaryLearning.Episode[] Episodes);
    sealed class StageLearningScore
    {
        public int Count,Supported;
        decimal net,raw,corrected,old,rawMae,correctedMae,oldMae,rawMse,correctedMse,oldMse,
            rawBrier,correctedBrier,grossError,dragError,knownCostFloor,actualDrag;
        public void Add(NativeStageMonetaryLearning.Episode e,NativeStageMonetaryLearning.Forecast f,NativeStageMonetaryLearning.Estimate p)
        {
            Count++;if(p.Observations>0)Supported++;
            net+=e.Net;raw+=f.Net;corrected+=p.Net;old+=f.OriginalAdjustedNet;
            decimal a=f.Net-e.Net,b=p.Net-e.Net,c=f.OriginalAdjustedNet-e.Net;
            rawMae+=Math.Abs(a);correctedMae+=Math.Abs(b);oldMae+=Math.Abs(c);
            rawMse+=a*a;correctedMse+=b*b;oldMse+=c*c;
            decimal y=e.Net>0m?1m:0m;rawBrier+=(f.Positive-y)*(f.Positive-y);correctedBrier+=(p.Positive-y)*(p.Positive-y);
            grossError+=f.Gross-e.Gross;
            // Expected gross-net difference is an implied drag, not a quoted tariff.
            dragError+=(f.Gross-f.Net)-(e.Gross-e.Net);knownCostFloor+=f.Cost+f.FundingCeiling;actualDrag+=e.Gross-e.Net;
        }
        public object Report()=>new{Count,Supported,ActualNetSum=net,RawNetSum=raw,LocalStageNetSum=corrected,OriginalPolicyAdjustedSum=old,
            RawMae=rawMae/Count,LocalStageMae=correctedMae/Count,OriginalPolicyMae=oldMae/Count,
            RawMse=rawMse/Count,LocalStageMse=correctedMse/Count,OriginalPolicyMse=oldMse/Count,
            RawBrier=rawBrier/Count,LocalStageBrier=correctedBrier/Count,
            GrossForecastErrorSum=grossError,ImpliedDragErrorSum=dragError,KnownCostAndFundingCeilingSum=knownCostFloor,ActualDragSum=actualDrag};
    }
    sealed class ObserverTransferScore
    {
        public int Count,Unknown;
        decimal actual,basePrediction,localPrediction,baseMae,localMae,baseMse,localMse,baseBrier,localBrier;
        public void Add(decimal y,NativeCausalMonetaryForecast? p)
        {
            if(p is null){Unknown++;return;}
            Count++;actual+=y;basePrediction+=p.FamilyMeanNetR;localPrediction+=p.LocalMeanNetR;
            decimal a=p.FamilyMeanNetR-y,b=p.LocalMeanNetR-y,win=y>0m?1m:0m;
            baseMae+=Math.Abs(a);localMae+=Math.Abs(b);baseMse+=a*a;localMse+=b*b;
            baseBrier+=(p.FamilyPositiveFraction-win)*(p.FamilyPositiveFraction-win);
            localBrier+=(p.LocalPositiveFraction-win)*(p.LocalPositiveFraction-win);
        }
        decimal? Mean(decimal v)=>Count==0?null:v/Count;
        public object Report()=>new{Count,Unknown,ActualMeanR=Mean(actual),FamilyMeanR=Mean(basePrediction),LocalMeanR=Mean(localPrediction),
            FamilyMaeR=Mean(baseMae),LocalMaeR=Mean(localMae),FamilyMseR=Mean(baseMse),LocalMseR=Mean(localMse),
            FamilyBrier=Mean(baseBrier),LocalBrier=Mean(localBrier)};
    }
    public static int RunStageMonetaryLearning(string inputPath,string output)
    {
        var input=JsonSerializer.Deserialize<StageLearningInput>(File.ReadAllBytes(inputPath),Json)!;
        if(input.Study!="OWNER_STAGE_SEPARATED_MONETARY_LEARNING_1"||input.Scenario is <0 or >2||
            !(input.SelectionFrom<input.EvaluationFrom&&input.EvaluationFrom<input.End)||
            input.Labels.Any(x=>!NativeCausalMonetaryCalibration.Valid(x)||x.AvailableAt>=input.End||
                x.Population is not ("OBSERVER_ADMISSION_KEY" or "OBSERVER_NO_ADMISSION_KEY"))||
            input.Episodes.Any(x=>!NativeStageMonetaryLearning.Valid(x)||x.AvailableAt>=input.End||x.DecisionAt<input.SelectionFrom)||
            input.Labels.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Count()!=input.Labels.Length||
            input.Episodes.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=input.Episodes.Length)
            throw new InvalidDataException("STAGE_LEARNING_INPUT_BINDING");
        string Period(long t)=>t<input.SelectionFrom?"INITIAL":t<input.EvaluationFrom?"SELECTION":"LATER";
        var stages=new Dictionary<(Stage Stage,string Period,string Volume),StageLearningScore>();
        var labelScores=new Dictionary<(string Population,string Period),ObserverTransferScore>();
        var support=new Dictionary<(Stage Stage,int Days),int>();
        var matured=input.Episodes.OrderBy(e=>e.AvailableAt).ThenBy(e=>e.Id,StringComparer.Ordinal).ToArray();
        var tasks=input.Episodes.SelectMany(e=>new[]{Stage.Admission,Stage.Fill}.Select(s=>(Episode:e,Stage:s,Receipt:NativeStageMonetaryLearning.Receipt(e,s))))
            .Where(x=>x.Receipt is not null).OrderBy(x=>x.Receipt!.At).ThenBy(x=>x.Episode.Id,StringComparer.Ordinal).ToArray();
        var learner=new NativeStageMonetaryLearning.Learner();int cursor=0;
        foreach(var t in tasks)
        {
            var e=t.Episode;var f=t.Receipt!;
            while(cursor<matured.Length&&matured[cursor].AvailableAt<f.At)learner.Observe(matured[cursor++]);
            var p=learner.Predict(e.Symbol,e.Family,e.Side,t.Stage,f);
            if(p.LatestAvailableAt>=f.At)throw new InvalidDataException("STAGE_LEARNING_FUTURE");
            support[(t.Stage,p.Days)]=support.GetValueOrDefault((t.Stage,p.Days))+1;
            string volume=e.Admission.Units==e.FilledUnits?"SAME":"RESIZED";
            foreach(var k in new[]{(t.Stage,"ALL","ALL"),(t.Stage,Period(f.At),"ALL"),(t.Stage,"ALL",volume)})
            {
                if(!stages.TryGetValue(k,out var score))stages.Add(k,score=new());
                score.Add(e,f,p);
            }
        }
        // Observer-only training. Funded episodes are separate test targets,
        // never added to observer history; same-key outcomes are not duplicated.
        var labels=input.Labels.OrderBy(x=>x.AvailableAt).ThenBy(x=>x.PositionId,StringComparer.Ordinal).ToArray();
        var targets=input.Labels.Select(l=>(l.DecisionAt,l.Symbol,l.Family,l.Side,l.Population,Y:l.NetEur/l.RiskEur))
            .Concat(input.Episodes.Select(e=>(DecisionAt:e.FillAt,e.Symbol,e.Family,e.Side,Population:"FUNDED_FILL_TRANSFER_DIAGNOSTIC",Y:e.Net/e.FillRisk)))
            .OrderBy(x=>x.DecisionAt).ToArray();
        var observer=new NativeCausalMonetaryCalibration();cursor=0;
        foreach(var t in targets)
        {
            while(cursor<labels.Length&&labels[cursor].AvailableAt<t.DecisionAt)observer.Observe(labels[cursor++]);
            if(t.DecisionAt<input.SelectionFrom)continue;
            var p=observer.Estimate(t.Symbol,t.Family,t.Side,t.DecisionAt);
            foreach(var k in new[]{(t.Population,Period(t.DecisionAt)),(t.Population,"ALL")})
            {
                if(!labelScores.TryGetValue(k,out var score))labelScores.Add(k,score=new());
                score.Add(t.Y,p);
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{input.Study,input.Scenario,
            InputSha256=FactorialFileSha(inputPath),UniqueFundedEpisodes=input.Episodes.Length,ObserverLabels=input.Labels.Length,
            ResizedEpisodes=input.Episodes.Count(e=>e.Admission.Units!=e.FilledUnits),
            StageReports=stages.OrderBy(x=>x.Key.Stage).ThenBy(x=>x.Key.Period).ThenBy(x=>x.Key.Volume)
                .Select(x=>new{Stage=x.Key.Stage.ToString(),x.Key.Period,x.Key.Volume,Metrics=x.Value.Report()}),
            Support=support.OrderBy(x=>x.Key.Stage).ThenBy(x=>x.Key.Days).Select(x=>new{Stage=x.Key.Stage.ToString(),x.Key.Days,Count=x.Value}),
            ObserverReports=labelScores.OrderBy(x=>x.Key.Population).ThenBy(x=>x.Key.Period)
                .Select(x=>new{x.Key.Population,x.Key.Period,Metrics=x.Value.Report()}),
            ObserverTransferRiskUnitsOnly=true,StageHistoriesPooled=false,ConditionalObserverLabelsAreActualFills=false,
            OriginalPoliciesReplayed=0,NewFundedPortfolio=false,Orders=0,CloudActivated=false,IndependentConfirmation=false},Json));
        return 0;
    }
}
