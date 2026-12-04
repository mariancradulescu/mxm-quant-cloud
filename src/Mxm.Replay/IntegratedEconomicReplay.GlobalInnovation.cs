using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    sealed record InnovationCase(string Id,string Scope,NativeEurDevelopmentProfile Profile);
    sealed record InnovationPlan(string Study,string SourceSha256,long SelectionFrom,long EvaluationFrom,long End,
        InnovationCase[] Cases);
    public static int RunGlobalInnovation(string protocol,string sourcePath,string directory,string tapePath,string stressText,string registryPath)
    {
        var bytes=File.ReadAllBytes(protocol);var p=JsonSerializer.Deserialize<InnovationPlan>(bytes,Json)!;
        if(p.Study!="MONETARY_GLOBAL_RECONSTRUCTIBLE_INNOVATION_1"||p.SourceSha256!=FactorialFileSha(sourcePath)||
            p.Cases.Length!=7||p.Cases.Select(c=>c.Id).Distinct().Count()!=7||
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
        long contextAt=-1;NativeSourceSeries[] context=Array.Empty<NativeSourceSeries>();
        var contextClocks=input.Markets.SelectMany(m=>m.Market.H1.Select(b=>b.CloseAt)).Distinct().OrderBy(x=>x).ToArray();
        var phases=new List<object>();var timer=System.Diagnostics.Stopwatch.StartNew();
        void Observe(long from,long through)
        {
            for(long at=from+EurOffset;at<through;at+=EurStep)
            {
                int i=Array.BinarySearch(contextClocks,at);i=i<0?~i:i;
                long latest=i>0?contextClocks[i-1]:-1;
                if(contextAt!=latest)
                {
                    context=NativeComplementarySources.ClosedSeries(input.Markets.Select(m=>
                        new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)),at);
                    contextAt=latest;
                }
                source.BeginHistoricalClock();
                var markets=streams.Values.Select(s=>source.Frame(s,at,scenario,stress,general:true)).OfType<Ucp1MarketFrame>().ToArray();
                foreach(var c in cases)
                {
                    var eligible=markets.Where(m=>c.Case.Scope=="ALL"||c.Case.Scope=="WITHOUT_US500"&&m.Symbol!="US500"||
                        c.Case.Scope=="US500_ONLY"&&m.Symbol=="US500").ToArray();
                    var frame=new Ucp1Frame(at,eligible){ContextualH1Sources=context};
                    tape.Between(c.Book,at-1,source,streams,scenario,stress);
                    source.Advance(c.Book,frame with {Protection=tape.GridCoverage(c.Book,at)},streams,scenario,stress);
                }
            }
        }
        Observe(p.SelectionFrom,p.EvaluationFrom);
        phases.Add(new{Phase="SELECTION_BEFORE_LATER",Milliseconds=timer.Elapsed.TotalMilliseconds,
            Books=cases.Select(c=>new{c.Case.Id,Score=PavCashScore(c.Book,p.SelectionFrom,p.EvaluationFrom)}).ToArray()});
        Observe(p.EvaluationFrom,p.End);
        var saved=Path.Combine(directory,"checkpoints","TERMINAL");Directory.CreateDirectory(saved);
        foreach(var c in cases)c.Book.WriteHistoricalEurCheckpoint(Path.Combine(saved,c.Case.Id+".json"));
        var output=new{p.Study,ProtocolSha256=GeneralSha(bytes),p.SourceSha256,Stress=stress,p.SelectionFrom,p.EvaluationFrom,p.End,
            Phases=phases,EvaluationMilliseconds=timer.Elapsed.TotalMilliseconds,
            CommonBooks=cases.Select(c=>new{c.Case.Id,c.Case.Scope,c.Case.Profile,
                Result=HistoricalBook(c.Book,new[]{p.SelectionFrom,p.EvaluationFrom,p.End}),
                HeldOutMonetary=PavCashScore(c.Book,p.EvaluationFrom,p.End),
                Details=EconomicStudyDetails(c.Book,source,streams)}).ToArray(),
            SharedPortfolioEvaluations=cases.Length,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            FullRamLossEconomicRecoveryCertified=false,NativeCliOptimizationPasses=0,IndependentConfirmationCertified=false,
            Caveat="EXPOSED_AUTHENTIC_PRICE_SOURCE_CONDITIONAL_EXECUTION_FINANCING_AND_FX; NO_PROMOTION; PRICE_MODEL_REBUILD_IS_NOT_FULL_POLICY_RECOVERY"};
        File.WriteAllBytes(Path.Combine(directory,"result.json"),JsonSerializer.SerializeToUtf8Bytes(output,Json));
        File.WriteAllBytes(Path.Combine(directory,"holding-valuation-gaps.json"),JsonSerializer.SerializeToUtf8Bytes(source.HoldingValuationGapReport(),Json));
        Console.WriteLine("GLOBAL_INNOVATION_COMPLETE cost="+stressText+" books="+cases.Length+" ms="+timer.Elapsed.TotalMilliseconds);
        return 0;
    }
}
