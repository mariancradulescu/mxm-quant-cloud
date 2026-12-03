using System.Text.Json;
using System.IO.Compression;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record EconomicAuditPair(NativeOpportunityRewardPrediction Prediction,NativeOpportunitySourceOutcome Outcome);
    public static int RunEconomicDecisionAudit(string inputPath,string boundariesPath,string outputPath)=>
        RunEconomicDecisionAuditAsync(inputPath,boundariesPath,outputPath).GetAwaiter().GetResult();
    static async Task<int> RunEconomicDecisionAuditAsync(string inputPath,string boundariesPath,string outputPath)
    {
        using var boundaries=JsonDocument.Parse(File.ReadAllBytes(boundariesPath));
        long evaluation=boundaries.RootElement.GetProperty("EvaluationFrom").GetInt64();
        long selection=boundaries.RootElement.GetProperty("SelectionFrom").GetInt64();
        if(selection>=evaluation)throw new InvalidDataException("ECONOMIC_AUDIT_CHRONOLOGY");
        var audits=new Dictionary<string,NativeEconomicDecisionAudit>{{"LATER",new()},{"SELECTION",new()}};
        using var source=File.OpenRead(inputPath);
        using var compressed=new GZipStream(source,CompressionMode.Decompress);
        // Stream original Decimal pairs; maintain aggregates and identities,
        // without materializing another complete error-history array.
        await foreach(var pair in JsonSerializer.DeserializeAsyncEnumerable<EconomicAuditPair>(compressed,Json))
        {
            if(pair is null||pair.Outcome.DecisionAt<selection)throw new InvalidDataException("ECONOMIC_AUDIT_SELECTION");
            audits[pair.Outcome.DecisionAt>=evaluation?"LATER":"SELECTION"].Add(pair.Prediction,pair.Outcome);
        }
        File.WriteAllBytes(outputPath,JsonSerializer.SerializeToUtf8Bytes(new {
            Study="ECONOMIC_DECISION_ERROR_DECOMPOSITION_1",InputSha256=FactorialFileSha(inputPath),
            BoundariesSha256=FactorialFileSha(boundariesPath),Phases=audits.ToDictionary(x=>x.Key,x=>x.Value.Snapshot()),
            OriginalDecimalValuesPreserved=true,AllPhasesExposedDevelopment=true,
            FundedPortfolio=false,IndependentConfirmation=false,Promoted=false,Orders=0,CloudActivated=false
        },Json));
        return 0;
    }
    public static int RunOriginalStageSurface(string directory,string outputPath)
    {
        var points=new List<NativeEconomicSurfacePoint>();var interactions=new List<object>();
        var sources=new List<object>();
        for(int scenario=0;scenario<3;scenario++)
        {
            string path=Path.Combine(directory,"S"+scenario,"comparison.json");
            using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
            var books=doc.RootElement.GetProperty("Books");
            sources.Add(new {Scenario=scenario,Sha256=FactorialFileSha(path)});
            foreach(var book in books.EnumerateObject())
            {
                foreach(var window in new[]{"Full","Later"})
                {
                    var values=book.Value.GetProperty(window);
                    var gates=new List<string>();
                    if(!book.Value.GetProperty("Hard21").GetBoolean())gates.Add("HARD21_NOT_MET");
                    if(book.Value.GetProperty("UnknownEquityClocks").GetInt32()>0)gates.Add("EQUITY_PATH_UNKNOWN");
                    gates.Add("CONTINUOUS_DRAWDOWN_UNCERTIFIED");gates.Add("INDEPENDENT_CONFIRMATION_ABSENT");
                    decimal net=values.GetProperty("NetClosedEur").GetDecimal(),gross=values.GetProperty("GrossClosedEur").GetDecimal();
                    points.Add(new($"S{scenario}/{window}/{book.Name}",new(){{"Scenario","S"+scenario},{"Window",window},{"Policy",book.Name}},
                        new(){{"ClosedNetEur",net},{"ClosedGrossEur",gross},{"ClosedCostEur",gross-net},
                            {"SampledDrawdown",book.Value.GetProperty("SampledDrawdown").GetDecimal()}},gates.ToArray()));
                }
            }
            foreach(var window in new[]{"Full","Later"})
            {
                decimal Value(string policy,string metric)=>books.GetProperty(policy).GetProperty(window).GetProperty(metric).GetDecimal();
                interactions.Add(new {Scenario=scenario,Window=window,
                    Net=NativeEconomicSurface.Interaction(Value("CONTROL","NetClosedEur"),Value("ADMISSION_GN","NetClosedEur"),
                        Value("FILL_GN","NetClosedEur"),Value("BOTH_GN","NetClosedEur")),
                    Gross=NativeEconomicSurface.Interaction(Value("CONTROL","GrossClosedEur"),Value("ADMISSION_GN","GrossClosedEur"),
                        Value("FILL_GN","GrossClosedEur"),Value("BOTH_GN","GrossClosedEur"))});
            }
        }
        var objectives=new Dictionary<string,bool>{{"ClosedNetEur",true},{"ClosedCostEur",false}};
        // Compare alternatives only within their matched scenario and window;
        // no Pareto selection across different cost worlds or durations.
        var fronts=points.GroupBy(x=>(x.Coordinates["Scenario"],x.Coordinates["Window"])).Select(g=>new {
            Scenario=g.Key.Item1,Window=g.Key.Item2,
            QualifiedFrontier=NativeEconomicSurface.Pareto(g.ToArray(),objectives),
            DiagnosticFrontier=NativeEconomicSurface.Pareto(g.ToArray(),objectives,false)}).ToArray();
        File.WriteAllBytes(outputPath,JsonSerializer.SerializeToUtf8Bytes(new {Study="ORIGINAL_STAGE_INTERACTION_SURFACE_1",
            Sources=sources,Points=points,Interactions=interactions,Frontiers=fronts,
            NativeCliCommand=false,SourcePoliciesRerun=false,TerminalEquitySubstitutedByClosedNet=false,
            IndependentConfirmation=false,Promoted=false,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
