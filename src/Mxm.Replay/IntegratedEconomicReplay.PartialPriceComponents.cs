using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string PartialPriceStudy="OWNER_PARTIAL_PRICE_COMPONENTS_1";
    sealed class PartialPriceScore
    {
        public long N,Training,PartialTraining,Covered;
        public decimal Mse,Mae,Pinball,Brier,SignedPrice;
        public void Add(NativePartialPriceForecast f,decimal y,bool zero)
        {
            decimal mean=zero?0m:f.Mean,e=mean-y;N++;Training+=f.Samples;PartialTraining+=f.EndpointWithoutPathSamples;
            Mse+=e*e;Mae+=Math.Abs(e);SignedPrice+=Math.Sign(mean)*y;
            if(y>=f.Lower&&y<=f.Upper)Covered++;
            decimal Pin(decimal x,decimal p)=>y>=x?p*(y-x):(1m-p)*(x-y);
            Pinball+=(Pin(f.Lower,.1m)+Pin(f.Median,.5m)+Pin(f.Upper,.9m))/3m;
            decimal pe=f.PositiveProbability-(y>0m?1m:0m);Brier+=pe*pe;
        }
    }
    public static int RunPartialPriceComponents(string protocol,string sourcePath,string output,bool historicalRawWindow=false)
    {
        var p=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(protocol),Json)!;
        EerInput input;using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        if(p.Study!=PartialPriceStudy||p.Start!=input.Start||p.End!=input.End||
            p.SourceProtocolSha256!=input.ProtocolSha256||p.EvidenceManifestSha256!=input.EvidenceManifestSha256||
            !(p.Start<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End))
            throw new InvalidDataException("PARTIAL_PRICE_SOURCE_BINDING");
        var series=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
        var panel=new NativePartialPricePanel(series);var daily=new Dictionary<(string Phase,int H,string Target,string Scope,string Model,long Day,string Symbol),PartialPriceScore>();
        var coverage=new Dictionary<(string Phase,int H,string Target,string Scope,string Status),long>();
        void Count(string phase,int h,string target,string scope,string status)
        {var k=(phase,h,target,scope,status);coverage[k]=coverage.GetValueOrDefault(k)+1;}
        foreach(var local in series)
        {
            // State at each unique origin is built only from bars already closed
            // at that origin; indexed later bars are never read by State.
            var states=local.Bars.OrderBy(b=>b.CloseAt).Select(b=>panel.State(local.Symbol,b.CloseAt,b.CloseAt+EurOffset))
                .OfType<NativePartialPriceState>().ToArray();
            for(int i=0;i<states.Length;i++)
            {
                var state=states[i];long at=state.Origin+EurOffset;
                if(at<p.SelectionFrom||at>=p.End)continue;
                string phase=at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                foreach(int h in new[]{1,2})
                {
                    long targetAt=state.Origin+h*NativePartialPricePanel.Hour;
                    if(targetAt>=p.End||at<p.EvaluationFrom&&targetAt>=p.EvaluationFrom)continue;
                    // The corrected entry point must not discard compatible
                    // observations in the caller before the native selector.
                    var prefix=historicalRawWindow?states.Skip(Math.Max(0,i-74)).Take(Math.Min(i,74)):states.Take(i);
                    var history=prefix.Where(s=>s.Origin+h*NativePartialPricePanel.Hour<at)
                        .Select(s=>new NativePartialPriceRow(s,panel.Label(s,h,at-1))).ToArray();
                    foreach(var target in Enum.GetValues<NativePriceComponent>())
                    {
                        if(h==1&&target==NativePriceComponent.ObservedBarExtremaOrder)continue;
                        string name=target.ToString();
                        var predictions=new List<(string Scope,string Model,NativePartialPriceForecast Forecast,bool Zero)>();
                        void Group(string scope,int support,int[] masks)
                        {
                            Count(phase,h,name,scope,"REQUESTED");
                            var forecasts=masks.Select(mask=>NativePartialPriceModel.Estimate(history,state,at,target,mask,support,historicalRawWindow?
                                NativePartialHistorySelection.HistoricalRaw72:NativePartialHistorySelection.Compatible72)).ToArray();
                            if(forecasts.Any(f=>f is null)){Count(phase,h,name,scope,"MODEL_UNSUPPORTED");return;}
                            if(forecasts.Select(f=>f!.Samples).Distinct().Count()!=1||forecasts.Select(f=>f!.LatestAvailableAt).Distinct().Count()!=1)
                                throw new InvalidDataException("PARTIAL_PRICE_PAIRED_SUPPORT");
                            Count(phase,h,name,scope,"MODEL_SUPPORTED");
                            foreach(var f in forecasts)
                                predictions.Add((scope,f!.Mask==-1?"PAST_EMPIRICAL":"MASK_"+f.Mask,f,false));
                            if(target==NativePriceComponent.Endpoint)predictions.Add((scope,"ZERO_MOVEMENT",forecasts[0]!,true));
                        }
                        Group("OWN_BASE",0,new[]{-1,0});
                        Group("OWN_LOCAL_FULL",3,new[]{-1,3});
                        Group("COMMON_BLOCKS",7,new[]{-1,0,1,2,3,4,5,6,7});
                        Group("LAGGED_PEER_INCREMENT",15,new[]{-1,7,15});
                        // Read the evaluation label only after all forecasts freeze.
                        var y=panel.Label(state,h,targetAt).Value(target);
                        if(y is null){Count(phase,h,name,"LABEL","UNKNOWN");continue;}
                        Count(phase,h,name,"LABEL","KNOWN");
                        foreach(var group in predictions.GroupBy(f=>f.Scope))
                        {
                            Count(phase,h,name,group.Key,"SCORED");
                            foreach(var pred in group)
                            {
                                var k=(phase,h,name,pred.Scope,pred.Model,at/NativePartialPricePanel.Day,local.Symbol);
                                if(!daily.TryGetValue(k,out var score))daily.Add(k,score=new());
                                score.Add(pred.Forecast,y.Value,pred.Zero);
                            }
                        }
                    }
                }
            }
            Console.WriteLine("PARTIAL_PRICE_SYMBOL "+local.Symbol+" states="+states.Length);
        }
        var rows=daily.Select(x=>new{x.Key.Phase,x.Key.H,x.Key.Target,x.Key.Scope,x.Key.Model,x.Key.Day,x.Key.Symbol,
            x.Value.N,x.Value.Training,x.Value.PartialTraining,
            Mse=x.Value.Mse/x.Value.N,Mae=x.Value.Mae/x.Value.N,Pinball=x.Value.Pinball/x.Value.N,
            Brier=x.Value.Brier/x.Value.N,Coverage=(decimal)x.Value.Covered/x.Value.N,SignedPrice=x.Value.SignedPrice/x.Value.N}).ToArray();
        var summaries=rows.GroupBy(x=>(x.Phase,x.H,x.Target,x.Scope,x.Model)).Select(g=>
        {
            var days=g.GroupBy(x=>x.Day).ToArray();
            return new{g.Key.Phase,g.Key.H,g.Key.Target,g.Key.Scope,g.Key.Model,Days=days.Length,Observations=g.Sum(x=>x.N),
                TrainingAppearances=g.Sum(x=>x.Training),PartialPathEndpointTrainingAppearances=g.Sum(x=>x.PartialTraining),
                DayBalancedMse=days.Average(d=>d.Average(x=>x.Mse)),DayBalancedMae=days.Average(d=>d.Average(x=>x.Mae)),
                DayBalancedPinball=days.Average(d=>d.Average(x=>x.Pinball)),
                DayBalancedBrier=days.Average(d=>d.Average(x=>x.Brier)),DayBalancedCoverage=days.Average(d=>d.Average(x=>x.Coverage)),
                DayBalancedSignedPrice=days.Average(d=>d.Average(x=>x.SignedPrice))};
        }).ToArray();
        foreach(var g in summaries.GroupBy(x=>(x.Phase,x.H,x.Target,x.Scope)))
            if(g.Select(x=>x.Observations).Distinct().Count()!=1)throw new InvalidDataException("PARTIAL_PRICE_PAIRED_OUTCOMES");
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=historicalRawWindow?PartialPriceStudy:"OWNER_PARTIAL_PRICE_COMPONENTS_COMPATIBLE72_2",SourceSha256=FactorialFileSha(sourcePath),
            ProtocolSha256=FactorialFileSha(protocol),Summaries=summaries,Daily=rows,
            Coverage=coverage.Select(x=>new{x.Key.Phase,x.Key.H,x.Key.Target,x.Key.Scope,x.Key.Status,Count=x.Value}).ToArray(),
            NativePriceNormalization="OBSERVED_LOCAL_RANGE_NOT_MONETARY_R",Block8="ONE_HOUR_EARLIER_CLASS_PEERS_DISTINCT_FROM_SIMULTANEOUS_PEERS",
            ExtremaOrder="DISTINCT_OBSERVED_COMPLETED_BAR_EXTREMA_ONLY_NOT_INTRABAR_FIRST_TOUCH",
            SameSupportWithinEachScope=true,ScopePopulationsNotInterchangeable=true,IndependentConfirmation=false,
            PortfolioEvaluated=false,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
