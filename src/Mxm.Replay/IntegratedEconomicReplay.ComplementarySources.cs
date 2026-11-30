using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed class ComplementaryScore
    {
        public int Count,Directional,Correct,ZeroRank,Redundant;
        public decimal Loss,Brier,SignedGross,ActiveGross,FavorableLoss,AdverseLoss;
        public void Add(NativeSourceForecast forecast,decimal outcome,decimal favorable,decimal adverse)
        {
            Count++;decimal e=outcome-forecast.Mean;Loss+=e*e/forecast.HorizonBars;
            decimal p=forecast.PositiveFraction-(outcome>0m?1m:0m);Brier+=p*p;
            int side=Math.Sign(forecast.Mean);SignedGross+=side*outcome;
            if(forecast.Lower>0m||forecast.Upper<0m){Directional++;ActiveGross+=side*outcome;}
            if(side*outcome>0m)Correct++;
            if(forecast.Rank==0)ZeroRank++;
            Redundant+=forecast.RedundantFeatures.Length;
            FavorableLoss+=(forecast.Favorable-favorable)*(forecast.Favorable-favorable);
            AdverseLoss+=(forecast.Adverse-adverse)*(forecast.Adverse-adverse);
        }
    }
    public static int RunComplementaryInformation(string planPath,string sourcePath,string output)
    {
        var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        EerInput source;using(var file=File.OpenRead(sourcePath))source=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        if(plan.Study!="MONETARY_COMPLEMENTARY_SOURCES_1"||plan.SourceProtocolSha256!=source.ProtocolSha256||
            plan.EvidenceManifestSha256!=source.EvidenceManifestSha256||plan.Start!=source.Start||plan.End!=source.End)
            throw new InvalidDataException("COMPLEMENTARY_INFORMATION_SOURCE");
        var series=source.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
        var daily=new Dictionary<(string Phase,int Horizon,int Mask,long Day,string Symbol),ComplementaryScore>();
        var missing=new Dictionary<string,int>();int clocks=0,common=0,different=0;
        void Missing(string reason)=>missing[reason]=missing.GetValueOrDefault(reason)+1;
        long from=plan.SelectionFrom;
        foreach(long at in Enumerable.Range(0,checked((int)((plan.End-from)/3_600_000L))).Select(i=>from+i*3_600_000L+EurOffset))
        {
            foreach(var local in series)
            foreach(int horizon in new[]{1,2})
            {
                if(NativeComplementarySources.Observations(series,local.Symbol,at,horizon) is not { } observations)
                {Missing("MISSING_ALIGNED_CLASS_OR_PRICE_ACTIVITY_CONTEXT");continue;}
                var previous=local.Bars.LastOrDefault(b=>b.CloseAt<at);
                if(previous is null){Missing("MISSING_STATE");continue;}
                var future=local.Bars.Where(b=>b.OpenAt>=previous.CloseAt&&b.CloseAt<=previous.CloseAt+horizon*3_600_000L).ToArray();
                if(future.Length!=horizon||future[0].OpenAt!=previous.CloseAt||future[^1].CloseAt!=previous.CloseAt+horizon*3_600_000L||
                    future.Zip(future.Skip(1)).Any(p=>p.First.CloseAt!=p.Second.OpenAt))
                {Missing("MISSING_ADJACENT_FUTURE_PRICE_LABEL");continue;}
                if(future[^1].CloseAt>=plan.End||at<plan.EvaluationFrom&&future[^1].CloseAt>=plan.EvaluationFrom)
                {Missing("PURGED_CROSS_PHASE_OR_RIGHT_CENSORED_LABEL");continue;}
                var predictions=NativeComplementarySources.Masks.Select(mask=>(Mask:mask,
                    Forecast:NativeComplementarySources.Estimate(observations.Rows,observations.Target,at,mask,horizon,observations.Range))).ToArray();
                if(predictions.Any(p=>p.Forecast is null)){Missing("NO_COMMON_CHRONOLOGICAL_VALIDATION_SUPPORT");continue;}
                common++;if(predictions.Select(p=>p.Forecast!.Mean).Distinct().Count()>1)different++;
                decimal outcome=(future[^1].Close-previous.Close)/observations.Range;
                decimal favorable=Math.Max(0m,(future.Max(b=>b.High)-previous.Close)/observations.Range);
                decimal adverse=Math.Max(0m,(previous.Close-future.Min(b=>b.Low))/observations.Range);
                foreach(var (mask,f) in predictions)
                {
                    if(f!.LatestAvailableAt>=at)throw new InvalidDataException("COMPLEMENTARY_FUTURE_FORECAST");
                    var key=(at<plan.EvaluationFrom?"SELECTION":"LATER",horizon,mask,at/86_400_000L,local.Symbol);
                    if(!daily.TryGetValue(key,out var score))daily.Add(key,score=new());
                    score.Add(f,outcome,favorable,adverse);
                }
            }
            if(++clocks%24==0)Console.WriteLine($"COMPLEMENTARY_INFORMATION clocks={clocks} common={common}");
        }
        var rows=daily.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Horizon).ThenBy(x=>x.Key.Day).ThenBy(x=>x.Key.Symbol).ThenBy(x=>x.Key.Mask)
            .Select(x=>new{x.Key.Phase,x.Key.Horizon,x.Key.Mask,x.Key.Day,x.Key.Symbol,x.Value.Count,x.Value.Directional,x.Value.Correct,
                MeanSquaredError=x.Value.Loss/x.Value.Count,MeanBrier=x.Value.Brier/x.Value.Count,
                AllClockSignedGrossR=x.Value.SignedGross/x.Value.Count,ActiveGrossPerActiveObservationR=x.Value.Directional>0?x.Value.ActiveGross/x.Value.Directional:(decimal?)null,
                MeanRedundantColumns=x.Value.Redundant/(decimal)x.Value.Count,x.Value.ZeroRank,
                MeanFavorableSquaredError=x.Value.FavorableLoss/x.Value.Count,MeanAdverseSquaredError=x.Value.AdverseLoss/x.Value.Count}).ToArray();
        var summaries=rows.GroupBy(x=>(x.Phase,x.Horizon,x.Mask)).Select(g=>
        {
            var days=g.GroupBy(x=>x.Day).Select(d=>new{Loss=d.Average(x=>x.MeanSquaredError),Brier=d.Average(x=>x.MeanBrier),
                Gross=d.Average(x=>x.AllClockSignedGrossR)}).ToArray();
            return new{g.Key.Phase,g.Key.Horizon,g.Key.Mask,Days=days.Length,SymbolDays=g.Count(),Observations=g.Sum(x=>x.Count),
                Directional=g.Sum(x=>x.Directional),MeanDayBalancedSquaredError=days.Average(x=>x.Loss),
                MeanDayBalancedBrier=days.Average(x=>x.Brier),AllClockDayBalancedSignedGrossR=days.Average(x=>x.Gross)};
        }).ToArray();
        var marginal=new List<object>();
        foreach(var group in summaries.GroupBy(x=>(x.Phase,x.Horizon)))
        foreach(int block in new[]{1,2,4})
        foreach(int without in NativeComplementarySources.Masks.Where(mask=>(mask&block)==0))
        {
            var a=group.Single(x=>x.Mask==without);var b=group.Single(x=>x.Mask==(without|block));
            marginal.Add(new{group.Key.Phase,group.Key.Horizon,Block=block,WithoutMask=without,WithMask=without|block,
                a.Observations,DeltaSquaredError=b.MeanDayBalancedSquaredError-a.MeanDayBalancedSquaredError,
                DeltaBrier=b.MeanDayBalancedBrier-a.MeanDayBalancedBrier,
                DeltaAllClockSignedGrossR=b.AllClockDayBalancedSignedGrossR-a.AllClockDayBalancedSignedGrossR});
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=plan.Study,SourceSha256=FactorialFileSha(sourcePath),
            ProtocolSha256=FactorialFileSha(planPath),Masks=NativeComplementarySources.Masks,
            Blocks=new{Local=0,Multiscale=1,ActivityAndRange=2,ClassifiedPeers=4},CommonSymbolHorizonClocks=common,
            ClocksWithDifferentForecasts=different,Missing=missing,Summaries=summaries,MarginalContributions=marginal,Daily=rows,
            PriceProxyOnly=true,SameSupportAcrossAblations=true,IndependentConfirmation=false,Orders=0,CloudActivated=false,
            RiskNormalizedFundedReturnCertified=false,PortfolioEvaluated=false},Json));
        return 0;
    }
}
