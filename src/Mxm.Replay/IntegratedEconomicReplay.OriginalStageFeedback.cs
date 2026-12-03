using System.IO.Compression;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    static readonly string[] OriginalStageIds={"CONTROL","MEMORY","ADMISSION_GN","FILL_GN","BOTH_GN",
        "GROSS_ONLY","NET_ONLY","BOTH_GNP","CONTEXT_GN","TEMPORAL_GN"};
    sealed record OriginalLegacyBoundary(string Version,string Study,string OriginalRunId,decimal Stress,
        string SourceSha256,string ProtocolSha256,long Through,Dictionary<string,string> Files,
        Dictionary<string,string>? SelectionFiles=null);
    sealed record OriginalCoreEnvelope(string? CoreCheckpoint,Ucp1Checkpoint? CoreState=null,
        NativeOriginalDecisionMemory.Archive? OriginalMemory=null);
    static string OriginalCoreStateHash(Ucp1Checkpoint state,NativeOriginalDecisionMemory.Archive? memory)
    {
        using var hash=System.Security.Cryptography.SHA256.Create();
        using(var sink=new System.Security.Cryptography.CryptoStream(Stream.Null,hash,
            System.Security.Cryptography.CryptoStreamMode.Write,true))
        {
            using var writer=new Utf8JsonWriter(sink);
            NativeHistoricalCheckpointJson.WriteProperties(writer,new {Core=state with {OriginalDecisionArchive=null},OriginalMemory=memory});
        }
        return Convert.ToHexString(hash.Hash!).ToLowerInvariant();
    }
    static string VerifyOriginalCorePrefix(string path,NativeUnifiedPortfolioEngine restored)
    {
        using var file=File.OpenRead(path);
        var envelope=JsonSerializer.Deserialize<OriginalCoreEnvelope>(file,NativeHistoricalCheckpointJson.Options)!;
        var before=envelope.CoreState??JsonSerializer.Deserialize<Ucp1Checkpoint>(envelope.CoreCheckpoint!)!;
        var memory=envelope.OriginalMemory??(before.OriginalDecisionArchive is { } archive?
            JsonSerializer.Deserialize<NativeOriginalDecisionMemory.Archive>(archive):null);
        var after=restored.CaptureCoreState(includeTrace:false,includeOriginalArchive:false);
        string expected=OriginalCoreStateHash(before,memory),actual=OriginalCoreStateHash(after,restored.OriginalResearchArchive);
        if(expected!=actual)throw new InvalidDataException("ORIGINAL_BOUNDARY_CORE_ROUNDTRIP_MISMATCH");
        return expected;
    }
    static NativeOriginalFeedbackOptions? OriginalStageOptions(string id)=>id switch
    {
        "CONTROL" or "MEMORY"=>null,
        "ADMISSION_GN"=>new(ErrorBasis:"RAW_BASELINE_V2",Stages:"ADMISSION"),
        "FILL_GN"=>new(ErrorBasis:"RAW_BASELINE_V2",Stages:"FILL"),
        "BOTH_GN"=>new(ErrorBasis:"RAW_BASELINE_V2"),
        "GROSS_ONLY"=>new(AdjustNet:false,ErrorBasis:"RAW_BASELINE_V2"),
        "NET_ONLY"=>new(AdjustGross:false,ErrorBasis:"RAW_BASELINE_V2"),
        "BOTH_GNP"=>new(AdjustProbability:true,ErrorBasis:"RAW_BASELINE_V2"),
        "CONTEXT_GN"=>new(Context:"REGIME",ErrorBasis:"RAW_BASELINE_V2"),
        "TEMPORAL_GN"=>new(LookbackDays:14,ErrorBasis:"RAW_BASELINE_V2"),
        _=>throw new InvalidDataException("ORIGINAL_STAGE_AXIS")
    };
    static void VerifyOriginalStagePlan(PavMarketPlan p,EerInput input,decimal stress)
    {
        if(p.Exposure!=ExposedDevelopment||p.Start!=input.Start||p.End!=input.End||input.Markets.Length!=7||
            p.SourceProtocolSha256!=input.ProtocolSha256||p.EvidenceManifestSha256!=input.EvidenceManifestSha256||
            !(p.Start<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End)||
            !p.Stresses.SequenceEqual(new[]{0m,.5m,1m})||!p.Stresses.Contains(stress)||
            !p.OriginalInstruments.Order().SequenceEqual(input.Markets.Select(m=>m.Market.Name).Order())||
            !p.Variants.Select(v=>v.Id).SequenceEqual(OriginalStageIds))
            throw new InvalidDataException("ORIGINAL_STAGE_SOURCE_AND_TRIAL_BINDING");
        var control=p.Variants[0].Profile;
        if(!control.CompeteEconomicFamilies||!control.LearnFromOpportunityEpisodes||!control.ObserveFamilyDirectionsOnClosedBars||
            !control.UseMarketTimeFxValuation||!control.ReserveObservedBarGaps||!control.ReserveMarginForStopRisk||
            !control.UseWitnessedPortfolioDrawdownGuard||!control.ReservePreventiveDrawdownHeadroom||
            !control.PersistWitnessedPortfolioCloseUntilExecutable||!control.KeepAdmissionRiskAtFill||!control.ResizeWithinAdmissionRiskAtFill||
            control.CompetitiveOpportunitySource!="BOTH"||control.Pav1CompetitiveForecast!="NORMALIZED_DIRECT"||
            control.CompetitiveTransitionHistoryBars!=72||control.LifecycleEstimator!="CENTERED_TRANSFER"||
            control.EconomicGeometryTimeframe!="H1"||control.DistributionTargetRanges!=2.5m||control.EconomicManagement!="TRANSITION_VALUE"||
            control.CaptureOriginalDecisionMemory||control.OriginalDecisionFeedback is not null||control.CaptureRegimeTransitionContext)
            throw new InvalidDataException("ORIGINAL_STAGE_CONTROL_AND_PROTECTIONS");
        foreach(var v in p.Variants)
        {
            bool capture=v.Id!="CONTROL";
            if(v.UniverseCount!=7||v.Profile.CaptureOriginalDecisionMemory!=capture||v.Profile.CompactOriginalDecisionMemory!=capture||
                capture&&string.IsNullOrWhiteSpace(v.Profile.OriginalDecisionEpochId)||
                v.Profile.OriginalDecisionFeedback!=OriginalStageOptions(v.Id)||
                v.Profile.CaptureRegimeTransitionContext!=(v.Id=="CONTEXT_GN")||
                JsonSerializer.Serialize(v.Profile with {CaptureOriginalDecisionMemory=false,CompactOriginalDecisionMemory=false,
                    OriginalDecisionEpochId=null,OriginalDecisionFeedback=null,CaptureRegimeTransitionContext=false},Json)!=
                JsonSerializer.Serialize(control,Json))
                throw new InvalidDataException("ORIGINAL_STAGE_CONTROLLED_AXES");
        }
        if(p.Variants.Skip(1).Select(v=>v.Profile.OriginalDecisionEpochId).Distinct(StringComparer.Ordinal).Count()!=p.Variants.Length-1)
            throw new InvalidDataException("ORIGINAL_STAGE_EXECUTION_IDENTITIES");
    }
    static void WriteOriginalStageEvidence((string Id,NativeUnifiedPortfolioEngine Book)[] books,string directory,long later,long end)
    {
        var control=books.Single(b=>b.Id=="CONTROL").Book;var memory=books.Single(b=>b.Id=="MEMORY").Book;
        string MoneyEpisodes(NativeUnifiedPortfolioEngine b)=>JsonSerializer.Serialize(b.CompleteModelTrips.Select(e=>new
            {e.PositionId,e.Symbol,e.Family,e.Side,e.OpenAt,e.CloseAt,e.Units,e.GrossEur,e.NetEur,e.EntryRiskEur}),Json);
        bool ledger=JsonSerializer.Serialize(control.ModelSummary,Json)==JsonSerializer.Serialize(memory.ModelSummary,Json);
        bool curve=JsonSerializer.Serialize(control.CommonBookEquityPath,Json)==JsonSerializer.Serialize(memory.CommonBookEquityPath,Json);
        bool episodes=MoneyEpisodes(control)==MoneyEpisodes(memory);
        if(!ledger||!curve||!episodes)throw new InvalidDataException("ORIGINAL_MEMORY_ACTIVATION_CHANGED_FINANCIAL_CONTROL");
        File.WriteAllBytes(Path.Combine(directory,"control-memory-parity.json"),JsonSerializer.SerializeToUtf8Bytes(new
            {LedgerSummaryExact=ledger,EquityCurveExact=curve,FinancedEpisodeMoneyExact=episodes,
                LedgerChain=control.ModelSummary.EventChainHash,Orders=0,CloudActivated=false},Json));
        var summaries=new List<object>();
        using var file=File.Create(Path.Combine(directory,"original-decisions.jsonl.gz"));
        using var gzip=new GZipStream(file,CompressionLevel.Fastest);
        using var output=new StreamWriter(gzip);
        foreach(var c in books)
        {
            var counts=new Dictionary<string,long>(StringComparer.Ordinal);long rows=0,active=0;
            foreach(var receipt in c.Book.ReadOriginalDecisions())
            {
                var d=NativeOriginalDecisionMemory.Read(receipt);rows++;
                counts[d.Stage+"/"+d.Decision]=counts.GetValueOrDefault(d.Stage+"/"+d.Decision)+1;
                if(d.Stage is "ADMISSION" or "FILL"&&d.Prediction?.OriginalPayoffJson is { } json&&
                    JsonSerializer.Deserialize<NativeEurPayoff>(json)?.OriginalFeedback is not null)active++;
                output.WriteLine(JsonSerializer.Serialize(new{Book=c.Id,Receipt=receipt},Json));
            }
            var errors=c.Book.OriginalForecastErrors();
            File.WriteAllBytes(Path.Combine(directory,c.Id+"-management-remaining-labels.json"),
                JsonSerializer.SerializeToUtf8Bytes(c.Book.OriginalManagementLabels(),Json));
            File.WriteAllBytes(Path.Combine(directory,c.Id+"-original-errors.json"),JsonSerializer.SerializeToUtf8Bytes(errors,Json));
            summaries.Add(new{c.Id,Rows=rows,FeedbackActive=active,Counts=counts,Footprint=c.Book.OriginalMemoryFootprint(),
                Scores=new[]{("ALL",0L),("LATER_EXPOSED",later)}.SelectMany(phase=>new[]{"ADMISSION","FILL"}.Select(stage=>
                {
                    var q=errors.Where(e=>e.Stage==stage&&e.At>=phase.Item2&&e.AvailableAt<=end&&e.Status=="RECONCILED").ToArray();
                    return new {Phase=phase.Item1,Stage=stage,Scored=q.Length,
                        EffectiveGrossMae=q.Length==0?(decimal?)null:q.Average(e=>Math.Abs(e.GrossErrorEur!.Value)),
                        EffectiveNetMae=q.Length==0?(decimal?)null:q.Average(e=>Math.Abs(e.NetErrorEur!.Value)),
                        RawNetMae=q.Length==0?(decimal?)null:q.Average(e=>Math.Abs(e.Decomposition!.RawNetErrorEur!.Value)),
                        EffectiveBrier=q.Length==0?(decimal?)null:q.Average(e=>e.Brier),
                        RawBrier=q.Length==0?(decimal?)null:q.Average(e=>e.Decomposition!.RawBrier)};
                })).ToArray()});
        }
        File.WriteAllBytes(Path.Combine(directory,"original-memory-summary.json"),JsonSerializer.SerializeToUtf8Bytes(new
        {Study="MONETARY_ORIGINAL_STAGE_FEEDBACK_1",Books=summaries,OriginalPredictionsFromThisExecution=true,
            ObserverIsNotFundedCounterfactual=true,ManagementRemainingRewardScored=false,Orders=0,CloudActivated=false,
            IndependentConfirmationCertified=false},Json));
    }
}
