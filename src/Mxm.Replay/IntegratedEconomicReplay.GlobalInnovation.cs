using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    sealed record InnovationCase(string Id,string Scope,NativeEurDevelopmentProfile Profile)
    {public int HistoryBars {get;init;}=72;}
    sealed record InnovationPlan(string Study,string SourceSha256,long SelectionFrom,long EvaluationFrom,long End,
        InnovationCase[] Cases);
    sealed class InnovationForecastScore
    {
        public int Count,EmpiricalRangeHits;
        public decimal ModelAbsoluteError,ZeroAbsoluteError,LastChangeAbsoluteError,Brier,FavorableAbsoluteError,AdverseAbsoluteError;
    }
    public static int RunGlobalInnovation(string protocol,string sourcePath,string directory,string tapePath,string stressText,string registryPath)
    {
        var bytes=File.ReadAllBytes(protocol);var p=JsonSerializer.Deserialize<InnovationPlan>(bytes,Json)!;
        if(p.Study is not ("MONETARY_GLOBAL_RECONSTRUCTIBLE_INNOVATION_1" or "MONETARY_ECONOMIC_PRODUCTIVITY_2" or "MONETARY_ORDINAL_COHORT_1" or "MONETARY_REALIZABLE_SURFACE_1" or "MONETARY_RELATIVE_HORIZON_PRODUCTIVITY_1" or "MONETARY_MATCHED_HORIZON_1" or "MONETARY_MATCHED_EXECUTABLE_FX_1" or "MONETARY_HELD_INCREMENTAL_VALUE_1")||p.SourceSha256!=FactorialFileSha(sourcePath)||
            p.Cases.Length!=(p.Study is "MONETARY_MATCHED_HORIZON_1" or "MONETARY_MATCHED_EXECUTABLE_FX_1" or "MONETARY_HELD_INCREMENTAL_VALUE_1"?1:p.Study=="MONETARY_ECONOMIC_PRODUCTIVITY_2"?10:p.Study is "MONETARY_ORDINAL_COHORT_1" or "MONETARY_REALIZABLE_SURFACE_1" or "MONETARY_RELATIVE_HORIZON_PRODUCTIVITY_1"?3:7)||p.Cases.Select(c=>c.Id).Distinct().Count()!=p.Cases.Length||
            p.Cases.Any(c=>c.HistoryBars is not (72 or 288))||
            p.Cases.Any(c=>c.Scope is not ("ALL" or "WITHOUT_US500" or "US500_ONLY"))||
            !(p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End))
            throw new InvalidDataException("GLOBAL_INNOVATION_PREREGISTRATION");
        var stress=decimal.Parse(stressText,System.Globalization.CultureInfo.InvariantCulture);
        if(stress is not (0m or 1m))throw new ArgumentException("GLOBAL_INNOVATION_COST");
        EerInput input;using(var f=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(f,Json)!;
        if(input.Markets.Length!=61||!input.ExtendedEconomicContext)throw new InvalidDataException("GLOBAL_INNOVATION_SOURCE");
        Directory.CreateDirectory(directory);
        using var tape=new EerProtectionTape(tapePath);
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,MinimumFundingHorizonMs=3_600_000L,
            CaptureFamilyBarrierWindows=true,CaptureHoldingValuationGaps=true,RecoverFreshHoldingMarks=true,
            CaptureBetweenDecisionValuationGaps=true,RecoverFreshRegistryHoldingMarks=true,HeldRegistry=LoadValuationRegistry(registryPath)};
        var streams=input.Markets.ToDictionary(m=>m.Market.Name,m=>new EerStream(m),StringComparer.Ordinal);
        string scenario=EerHash(GeneralSha(bytes)+"|"+stressText);
        var cases=p.Cases.Select(c=>(Case:c,Book:new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe,
            fundingScenarioId:scenario,eurDevelopmentProfile:c.Profile))).ToArray();
        long contextAt=-1;var contexts=new Dictionary<int,NativeSourceSeries[]>();
        var contextClocks=input.Markets.SelectMany(m=>m.Market.H1.Select(b=>b.CloseAt)).Distinct().OrderBy(x=>x).ToArray();
        var phases=new List<object>();var timer=System.Diagnostics.Stopwatch.StartNew();
        var forecastScores=new Dictionary<(string Source,int Bars,string Phase),InnovationForecastScore>();
        var maturity=new List<(NativeInnovationForecast Forecast,int Bars,string Phase,decimal LastChange)>();
        var uniqueScores=new Dictionary<(string Source,int Bars,string Phase),InnovationForecastScore>();
        var firstSeen=new Dictionary<(string Symbol,string Source,int Bars,long Origin,long Until,int Horizon),NativeInnovationForecast>();
        var identityCounts=new Dictionary<string,int>();
        var uniquePending=new List<(NativeInnovationForecast Forecast,int Bars,string Phase,decimal LastChange)>();
        bool ordinalStudy=p.Study=="MONETARY_ORDINAL_COHORT_1";
        bool identityStudy=ordinalStudy&&stress==0m;
        var rankDiagnostics=new Dictionary<(string Source,string Phase),(int N,decimal Sum,decimal Min,decimal Max,int Increases,int Decreases)>();
        var priorWeight=new Dictionary<(string Symbol,string Source),decimal>();
        string predictionFolder=Path.Combine(directory,"checkpoints","PREDICTIVE");
        if(identityStudy)Directory.CreateDirectory(predictionFolder);
        using var predictions=identityStudy?new StreamWriter(Path.Combine(predictionFolder,"predictions.jsonl")):null;
        var actual=input.Markets.ToDictionary(m=>m.Market.Name,m=>m.Market.H1.ToDictionary(b=>b.CloseAt));
        void ScoreMatured(long at,List<(NativeInnovationForecast Forecast,int Bars,string Phase,decimal LastChange)> pendingRows,Dictionary<(string Source,int Bars,string Phase),InnovationForecastScore> scores)
        {
            foreach(var pending in pendingRows.Where(x=>x.Forecast.ValidUntil<at).ToArray())
            {
                pendingRows.Remove(pending);var f=pending.Forecast;
                if(!actual[f.Symbol].TryGetValue(f.ValidUntil,out var label))continue;
                var path=Enumerable.Range(1,f.HorizonBars).Select(j=>
                    actual[f.Symbol].TryGetValue(f.OriginAt+j*3_600_000L,out var bar)?bar:null).ToArray();
                if(path.Any(b=>b is null)||path.Select((b,j)=>b!.OpenAt==f.OriginAt+j*3_600_000L).Any(ok=>!ok))continue;
                decimal outcome=label.Close-f.AnchorPrice;
                var key=(f.Source,pending.Bars,pending.Phase);
                if(!scores.TryGetValue(key,out var score))scores[key]=score=new();
                score.Count++;score.ModelAbsoluteError+=Math.Abs(outcome-f.MeanPriceChange)/f.AnchorPrice;
                score.ZeroAbsoluteError+=Math.Abs(outcome)/f.AnchorPrice;score.LastChangeAbsoluteError+=Math.Abs(outcome-pending.LastChange*f.HorizonBars)/f.AnchorPrice;
                score.FavorableAbsoluteError+=Math.Abs(Math.Max(0m,path.Max(b=>b!.High)-f.AnchorPrice)-f.MeanFavorablePrice)/f.AnchorPrice;
                score.AdverseAbsoluteError+=Math.Abs(Math.Max(0m,f.AnchorPrice-path.Min(b=>b!.Low))-f.MeanAdversePrice)/f.AnchorPrice;
                decimal hit=outcome>0m?1m:0m;score.Brier+=(f.PositiveProbability-hit)*(f.PositiveProbability-hit);
                if(outcome>=f.EmpiricalLowerPriceChange&&outcome<=f.EmpiricalUpperPriceChange)score.EmpiricalRangeHits++;
            }
        }
        void Observe(long from,long through)
        {
            for(long at=from+EurOffset;at<through;at+=EurStep)
            {
                int i=Array.BinarySearch(contextClocks,at);i=i<0?~i:i;
                long latest=i>0?contextClocks[i-1]:-1;
                ScoreMatured(at,maturity,forecastScores);
                ScoreMatured(at,uniquePending,uniqueScores);
                if(contextAt!=latest)
                {
                    foreach(int count in p.Cases.Select(c=>c.HistoryBars).Concat(identityStudy?new[]{72}:Array.Empty<int>()).Distinct())
                        contexts[count]=NativeComplementarySources.ClosedSeries(input.Markets.Select(m=>
                            new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)),at,count);
                    if(p.Study=="MONETARY_ECONOMIC_PRODUCTIVITY_2"||identityStudy)
                    foreach(var entry in contexts)
                    foreach(string sourceName in new[]{NativeReconstructibleInnovation.Peer,NativeReconstructibleInnovation.Shock,NativeReconstructibleInnovation.Persistence}.Concat(identityStudy&&entry.Key==288?new[]{NativeReconstructibleInnovation.RankTransition,NativeReconstructibleInnovation.RankAdaptive}:Array.Empty<string>()))
                    foreach(var s in entry.Value)
                        if(NativeReconstructibleInnovation.Forecast(entry.Value,s.Symbol,at,sourceName) is { } forecast)
                        {
                            var bars=s.Bars;decimal last=bars.Length>=2&&bars[^2].CloseAt==bars[^1].OpenAt?
                                bars[^1].Close-bars[^2].Close:0m;
                            var observation=(forecast,entry.Key,forecast.OriginAt<p.EvaluationFrom?"EARLIER":"LATER",last);
                            maturity.Add(observation);
                            if(identityStudy)
                            {
                                var key=(forecast.Symbol,forecast.Source,entry.Key,forecast.OriginAt,forecast.ValidUntil,forecast.HorizonBars);
                                string kind=firstSeen.TryGetValue(key,out var previous)?NativeReconstructibleInnovation.CompareObservation(previous,forecast):"DISTINCT_OPPORTUNITY";
                                identityCounts[kind]=identityCounts.GetValueOrDefault(kind)+1;
                                if(previous is null)
                                {
                                    uniquePending.Add(observation);
                                    if(forecast.RankDiagnostic is { } d)
                                    {
                                        string phase=forecast.OriginAt<p.EvaluationFrom?"EARLIER":"LATER";
                                        var dk=(forecast.Source,phase);var sk=(forecast.Symbol,forecast.Source);
                                        var a=rankDiagnostics.GetValueOrDefault(dk);
                                        bool seen=priorWeight.TryGetValue(sk,out var prior);
                                        rankDiagnostics[dk]=(a.N+1,a.Sum+d.ContextWeight,a.N==0?d.ContextWeight:Math.Min(a.Min,d.ContextWeight),
                                            a.N==0?d.ContextWeight:Math.Max(a.Max,d.ContextWeight),a.Increases+(seen&&d.ContextWeight>prior?1:0),
                                            a.Decreases+(seen&&d.ContextWeight<prior?1:0));
                                        priorWeight[sk]=d.ContextWeight;
                                    }
                                }
                                predictions!.WriteLine(JsonSerializer.Serialize(new{Forecast=forecast,HistoryBars=entry.Key,Classification=kind,
                                    PredictorRevision=Environment.GetEnvironmentVariable("GITHUB_SHA"),ProtocolSha256=GeneralSha(bytes),SourceSha256=p.SourceSha256}));
                                firstSeen[key]=forecast;
                            }
                        }
                    contextAt=latest;
                }
                source.BeginHistoricalClock();
                var markets=streams.Values.Select(s=>source.Frame(s,at,scenario,stress,general:true)).OfType<Ucp1MarketFrame>().ToArray();
                foreach(var c in cases)
                {
                    var eligible=markets.Where(m=>c.Case.Scope=="ALL"||c.Case.Scope=="WITHOUT_US500"&&m.Symbol!="US500"||
                        c.Case.Scope=="US500_ONLY"&&m.Symbol=="US500").ToArray();
                    var frame=new Ucp1Frame(at,eligible){ContextualH1Sources=contexts[c.Case.HistoryBars]};
                    tape.Between(c.Book,at-1,source,streams,scenario,stress);
                    source.Advance(c.Book,frame with {Protection=tape.GridCoverage(c.Book,at)},streams,scenario,stress);
                }
            }
        }
        Observe(p.SelectionFrom,p.EvaluationFrom);
        phases.Add(new{Phase="SELECTION_BEFORE_LATER",Milliseconds=timer.Elapsed.TotalMilliseconds,
            Books=cases.Select(c=>new{c.Case.Id,Score=PavCashScore(c.Book,p.SelectionFrom,p.EvaluationFrom)}).ToArray()});
        Observe(p.EvaluationFrom,p.End);
        predictions?.Flush();
        var saved=Path.Combine(directory,"checkpoints","TERMINAL");Directory.CreateDirectory(saved);
        foreach(var c in cases)c.Book.WriteHistoricalEurCheckpoint(Path.Combine(saved,c.Case.Id+".json"));
        var output=new{p.Study,ProtocolSha256=GeneralSha(bytes),p.SourceSha256,Stress=stress,p.SelectionFrom,p.EvaluationFrom,p.End,
            Phases=phases,EvaluationMilliseconds=timer.Elapsed.TotalMilliseconds,
            CommonBooks=cases.Select(c=>new{c.Case.Id,c.Case.Scope,c.Case.HistoryBars,c.Case.Profile,
                Result=HistoricalBook(c.Book,new[]{p.SelectionFrom,p.EvaluationFrom,p.End}),
                HeldOutMonetary=PavCashScore(c.Book,p.EvaluationFrom,p.End),
                Details=EconomicStudyDetails(c.Book,source,streams)}).ToArray(),
            PredictiveComparisons=forecastScores.OrderBy(x=>x.Key.Source).ThenBy(x=>x.Key.Bars).ThenBy(x=>x.Key.Phase)
                .Select(x=>new{x.Key.Source,HistoryBars=x.Key.Bars,x.Key.Phase,x.Value.Count,
                    ModelMae=x.Value.ModelAbsoluteError/x.Value.Count,ZeroMae=x.Value.ZeroAbsoluteError/x.Value.Count,
                    LastChangeMae=x.Value.LastChangeAbsoluteError/x.Value.Count,Brier=x.Value.Brier/x.Value.Count,
                    EmpiricalRangeCoverage=x.Value.EmpiricalRangeHits/(decimal)x.Value.Count,
                    FavorableMae=x.Value.FavorableAbsoluteError/x.Value.Count,AdverseMae=x.Value.AdverseAbsoluteError/x.Value.Count,
                    Status="NORMALIZED_PRICE_RETURN_ERRORS_PAIRED_ZERO_LAST_CHANGE_BENCHMARKS_CORRELATED_EXPOSED_OBSERVATIONS"}).ToArray(),
            FirstObservationComparisons=uniqueScores.Select(x=>new{x.Key.Source,HistoryBars=x.Key.Bars,x.Key.Phase,x.Value.Count,
                ModelMae=x.Value.ModelAbsoluteError/x.Value.Count,ZeroMae=x.Value.ZeroAbsoluteError/x.Value.Count,
                LastChangeMae=x.Value.LastChangeAbsoluteError/x.Value.Count,Brier=x.Value.Brier/x.Value.Count,
                FavorableMae=x.Value.FavorableAbsoluteError/x.Value.Count,AdverseMae=x.Value.AdverseAbsoluteError/x.Value.Count}).ToArray(),
            ForecastIdentityCounts=identityCounts,UnmaturedDistinctObservations=uniquePending.Count,
            IdentityAuditExecuted=identityStudy,IdentityAuditScope=identityStudy?"S0_EXPOSED_SOURCE_REOBSERVATION_NOT_ORIGINAL_RECORDED_OUTPUTS":"NOT_EXECUTED",
            RankWeightDiagnostics=rankDiagnostics.Select(x=>new{x.Key.Source,x.Key.Phase,Count=x.Value.N,
                Mean=x.Value.Sum/x.Value.N,Minimum=x.Value.Min,Maximum=x.Value.Max,x.Value.Increases,x.Value.Decreases}).ToArray(),
            UnmaturedPredictiveObservations=maturity.Count,
            SharedPortfolioEvaluations=cases.Length,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            FullRamLossEconomicRecoveryCertified=false,NativeCliOptimizationPasses=0,IndependentConfirmationCertified=false,
            Caveat="EXPOSED_AUTHENTIC_PRICE_SOURCE_CONDITIONAL_EXECUTION_FINANCING_AND_FX; NO_PROMOTION; PRICE_MODEL_REBUILD_IS_NOT_FULL_POLICY_RECOVERY"};
        if(p.Study=="MONETARY_RELATIVE_HORIZON_PRODUCTIVITY_1")
            File.WriteAllBytes(Path.Combine(directory,"economic-productivity-feedback.json"),JsonSerializer.SerializeToUtf8Bytes(cases.Select(c=>new{
                c.Case.Id,Cells=NativeEconomicProductivityFeedback.Estimate(NativeEconomicProductivityFeedback.Reconstruct(c.Book.CompleteModelTrips,c.Book.ReconciledModelEpisodes,p.End),p.End),
                Scope="CONDITIONAL_FUNDED_CLOSED_EPISODES_ONLY_INITIAL_RESOURCE_HOUR_PROXY_NOT_COUNTERFACTUAL_NOT_RUNTIME_CERTIFICATE"}).ToArray(),Json));
        File.WriteAllBytes(Path.Combine(directory,"result.json"),JsonSerializer.SerializeToUtf8Bytes(output,Json));
        File.WriteAllBytes(Path.Combine(directory,"holding-valuation-gaps.json"),JsonSerializer.SerializeToUtf8Bytes(source.HoldingValuationGapReport(),Json));
        Console.WriteLine("GLOBAL_INNOVATION_COMPLETE cost="+stressText+" books="+cases.Length+" ms="+timer.Elapsed.TotalMilliseconds);
        return 0;
    }
}
