using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed class DecisionMarkScore
    {
        public int Count,Covered;
        public decimal NetError,NetSquared,NetPinball,MeanForecast,MeanObserved,PositiveBrier,FirstWitnessBrier,PredictedPositive,ObservedPositive;
        public void Add(NativeDecisionMarkTrajectory.PathValue f,NativeDecisionMarkTrajectory.PathValue y)
        {
            Count++;decimal e=f.MeanNet-y.MeanNet;
            NetError+=Math.Abs(e);NetSquared+=e*e;MeanForecast+=f.MeanNet;MeanObserved+=y.MeanNet;
            if(f.LowerDecileNet<=y.MeanNet&&y.MeanNet<=f.UpperDecileNet)Covered++;
            decimal Pin(decimal x,decimal p)=>y.MeanNet>=x?p*(y.MeanNet-x):(1m-p)*(x-y.MeanNet);
            NetPinball+=(Pin(f.LowerDecileNet,.1m)+Pin(f.MedianNet,.5m)+Pin(f.UpperDecileNet,.9m))/3m;
            decimal Square(decimal x)=>x*x;
            PositiveBrier+=Square(f.PositiveFraction-y.PositiveFraction);PredictedPositive+=f.PositiveFraction;ObservedPositive+=y.PositiveFraction;
            FirstWitnessBrier+=(Square(f.TargetWitnessFraction-y.TargetWitnessFraction)+Square(f.StopWitnessFraction-y.StopWitnessFraction)+
                Square(f.NeitherWitnessFraction-y.NeitherWitnessFraction))/3m;
        }
        public object Receipt()=>new{Count,MeanAbsoluteNetProxyError=NetError/Count,MeanSquaredNetProxyError=NetSquared/Count,
            MeanNetProxyPinball=NetPinball/Count,MeanForecastNetProxy=MeanForecast/Count,MeanObservedNetProxy=MeanObserved/Count,
            NetProxyCoverage=(decimal)Covered/Count,PositiveBrier=PositiveBrier/Count,FirstSampledWitnessBrier=FirstWitnessBrier/Count,
            MeanPredictedPositive=PredictedPositive/Count,MeanObservedPositive=ObservedPositive/Count};
    }
    public static int RunDecisionMarkTrajectory(string planPath,string sourcePath,string protectionPath,string output,string stressText)
    {
        var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        EerInput input;using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        decimal stress=decimal.Parse(stressText,System.Globalization.CultureInfo.InvariantCulture);
        if(plan.Study!="OWNER_DECISION_MARK_TRAJECTORY_1"||plan.Exposure!=ExposedDevelopment||
            plan.SourceProtocolSha256!=input.ProtocolSha256||plan.EvidenceManifestSha256!=input.EvidenceManifestSha256||
            plan.Start!=input.Start||plan.End!=input.End||!(plan.Start<plan.SelectionFrom&&plan.SelectionFrom<plan.EvaluationFrom&&plan.EvaluationFrom<plan.End)||
            !plan.Stresses.SequenceEqual(new[]{0m,.5m,1m})||!plan.Stresses.Contains(stress))
            throw new InvalidDataException("DECISION_MARK_SOURCE_BINDING");
        using var tape=new EerProtectionTape(protectionPath);
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,MinimumFundingHorizonMs=3_600_000L};
        var streams=input.Markets.ToDictionary(x=>x.Market.Name,x=>new EerStream(x),StringComparer.Ordinal);
        var quotes=input.Tapes.ToDictionary(t=>t.Name,StringComparer.Ordinal);
        var markets=input.Markets.ToDictionary(x=>x.Market.Name,x=>
        {
            var scheduled=(x.ScheduledClocks??Array.Empty<long>()).ToHashSet();
            var ambiguous=(x.AmbiguousCalendarClocks??Array.Empty<long>()).ToHashSet();
            var marks=quotes.GetValueOrDefault(x.Market.Name)?.Quotes
                .Where(q=>scheduled.Contains(q.At)&&!ambiguous.Contains(q.At))
                .Select(q=>new NativeDecisionMark(q.At,q.BidAt,q.AskAt,q.Bid,q.Ask))??Enumerable.Empty<NativeDecisionMark>();
            return new NativeDecisionMarkTrajectory.Market(x.Market.M5,marks);
        },StringComparer.Ordinal);
        var daily=new Dictionary<(string Phase,int Minute,int Horizon,int Side,int Mask,string Model,long Day,string Symbol,string Family),DecisionMarkScore>();
        var missing=new Dictionary<string,int>();int clocks=0,offers=0,states=0,labels=0,paired=0;
        void Miss(string k)=>missing[k]=missing.GetValueOrDefault(k)+1;
        string scenario=EerHash(FactorialFileSha(planPath)+"|"+stressText);
        for(long at=plan.SelectionFrom+EurOffset;at<plan.End;at+=900_000L)
        {
            source.BeginHistoricalClock();
            // Count genuine sampled-price support independently of whether a
            // complete executable monetary frame is available.
            foreach(var market in markets.Values)
            {
                if(market.At(at) is null){Miss("NO_DECISION_MARK_STATE");continue;}
                states++;
                foreach(int h in new[]{3,12})if(market.Outcome(at,1,h) is not null&&market.Outcome(at,-1,h) is not null)labels++;
            }
            var frames=streams.Values.Select(s=>source.Frame(s,at,scenario,stress,general:true)).OfType<Ucp1MarketFrame>().ToArray();
            var frame=new Ucp1Frame(at,frames);
            foreach(var m in frames)
            {
                var history=markets[m.Symbol];if(history.At(at) is not { } origin){Miss("NO_BOUND_MARK_STATE");continue;}
                var forecasts=new Dictionary<(int Side,int Horizon,int Mask,bool Conditional),NativeDecisionMarkTrajectory.Forecast?>();
                NativeDecisionMarkTrajectory.Forecast? Predict(int side,int horizon,int mask,bool conditional)
                {
                    var key=(side,horizon,mask,conditional);
                    if(!forecasts.TryGetValue(key,out var f)){f=history.Estimate(at,side,horizon,mask,conditional);forecasts.Add(key,f);}
                    return f;
                }
                var candidates=NativeEconomicMechanisms.All.Where(x=>x!=NativeEconomicMechanisms.Scored)
                    .SelectMany(f=>NativeEconomicMechanisms.Describe(f,m,at,2.5m,frame,"M15",.75m,true,6)).ToArray();
                foreach(var candidate in candidates)
                {
                    int side=candidate.Side;decimal units=m.Contract.MinimumUnits;
                    if(side<0&&streams[m.Symbol].Source.Market.DatedDevelopment?.ShortAllowed!=true){Miss("SHORT_NOT_AUTHORIZED");continue;}
                    offers++;
                    foreach(int h in new[]{3,12})
                    {
                        long end=at+h*EurStep;
                        if(end>=plan.End||at<plan.EvaluationFrom&&end>=plan.EvaluationFrom){Miss("PHASE_BOUNDARY");continue;}
                        if(history.Outcome(at,side,h) is not { } actual){Miss("NO_ADJACENT_WITNESSED_MARKS");continue;}
                        var carry=NativePortfolioFunding.OfferDebit(m,side,units,at,scenario,end);
                        if(carry is null){Miss("NO_HORIZON_FUNDING_CEILING");continue;}
                        var q=m.Quote;decimal slip=m.SlippagePerSideQuote,exit=q.LiquidationSlippagePerSide??slip;
                        var y=NativeDecisionMarkTrajectory.ObservedValue(origin,side,h,actual,end+1,q,units,candidate.Stop,candidate.Target,slip,exit,carry);
                        if(y is null){Miss("OBSERVED_PROXY_UNAVAILABLE");continue;}
                        foreach(int mask in new[]{0,3})
                        {
                            var b=Predict(side,h,mask,false);var c=Predict(side,h,mask,true);
                            if(b is null||c is null){Miss("NO_MATURED_PATH_SUPPORT_"+mask);continue;}
                            var baseline=NativeDecisionMarkTrajectory.Value(b,q,at,units,candidate.Stop,candidate.Target,slip,exit,carry);
                            var conditional=NativeDecisionMarkTrajectory.Value(c,q,at,units,candidate.Stop,candidate.Target,slip,exit,carry);
                            if(baseline is null||conditional is null){Miss("PROJECTED_PROXY_UNAVAILABLE_"+mask);continue;}
                            paired++;
                            void Add(string model,NativeDecisionMarkTrajectory.PathValue value)
                            {
                                var key=(at<plan.EvaluationFrom?"SELECTION":"LATER",(int)(at%3_600_000L/60_000L),h,side,mask,model,
                                    at/86_400_000L,m.Symbol,candidate.Family);
                                if(!daily.TryGetValue(key,out var score))daily.Add(key,score=new());
                                score.Add(value,y);
                            }
                            Add("EMPIRICAL",baseline);Add("CONDITIONAL",conditional);
                        }
                    }
                }
            }
            if(++clocks%96==0)Console.WriteLine($"DECISION_MARK clocks={clocks} paired={paired}");
        }
        var rows=daily.OrderBy(x=>x.Key.Phase).ThenBy(x=>x.Key.Minute).ThenBy(x=>x.Key.Horizon).ThenBy(x=>x.Key.Side)
            .ThenBy(x=>x.Key.Mask).ThenBy(x=>x.Key.Model).ThenBy(x=>x.Key.Day).ThenBy(x=>x.Key.Symbol).ThenBy(x=>x.Key.Family)
            .Select(x=>new{x.Key.Phase,x.Key.Minute,x.Key.Horizon,x.Key.Side,x.Key.Mask,x.Key.Model,x.Key.Day,x.Key.Symbol,x.Key.Family,Metrics=x.Value.Receipt()}).ToArray();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=plan.Study,SourceSha256=FactorialFileSha(sourcePath),ProtocolSha256=FactorialFileSha(planPath),
            Stress=stress,MarketCount=markets.Count,States=states,ValidSidePairedHorizonLabels=labels,CandidateOffers=offers,PairedModelEvaluations=paired,
            Missing=missing,Daily=rows,CurrentCostFxConditionalNetProxyOnly=true,FirstSampledWitnessOnly=true,FillProbabilityCertified=false,
            ContinuousPathCertified=false,PortfolioEvaluated=false,IndependentConfirmation=false,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
