using System;
using System.Linq;
using System.Text.Json;

namespace Mxm.Core;

// Historical-only wrapper. Existing cloud/live UCP1 checkpoint format remains unchanged.
public sealed partial class NativeUnifiedPortfolioEngine
{
    const string EurResearchCheckpointVersion="EUR_RESEARCH_STATE_V1";

    sealed record Cpe1FamilyResearchState(string Family,bool FundingAware,decimal[] GrossReturns,
        long[] CloseDays,decimal? LowerBound,bool ReturnsChanged,int Settled,int Winners);

    sealed record ResearchPlanSlots(string?[] Keys,int[] Free);

    // Preserve the traversal of the funded plan book across removal and slot
    // reuse. Restoration must not change the ordering of equal-clock marks.
    sealed class ResearchPlanOrder
    {
        readonly List<string?> keys;
        readonly Stack<int> free;

        public ResearchPlanOrder(IEnumerable<string> active,ResearchPlanSlots? restored=null)
        {
            keys=restored?.Keys.ToList()??active.Cast<string?>().ToList();
            free=new(restored?.Free.Reverse()??Array.Empty<int>());
            if(restored is not null &&
                (!keys.OfType<string>().SequenceEqual(active,StringComparer.Ordinal)||
                !restored.Free.OrderBy(i=>i).SequenceEqual(Enumerable.Range(0,keys.Count).Where(i=>keys[i] is null))))
                throw new ArgumentException("EUR_CHECKPOINT_PLAN_SLOTS");
        }

        public void Add(string id)
        {
            if(free.TryPop(out int slot))keys[slot]=id;
            else keys.Add(id);
        }

        public void Remove(string id)
        {
            int slot=keys.IndexOf(id);
            keys[slot]=null;
            free.Push(slot);
        }

        public IEnumerable<Ucp1Plan> Values(Dictionary<string,Ucp1Plan> plans) =>
            keys.OfType<string>().Select(id=>plans[id]);

        public ResearchPlanSlots Checkpoint()=>new(keys.ToArray(),free.ToArray());
    }

    sealed record EurResearchState(string Version,string? CoreCheckpoint,string Policy,string? FundingScenarioId,
        long LastAt,NativeEurCalibrationOutcome[] History,NativeEurOpportunity[] Opportunities,
        Ucp1EurDecisionActivity[] DecisionActivity,Ucp1MarginObservation[] MarginMaxima,
        Ucp1MarginObservation[] MarginExceedances,Cpe1FamilyResearchState[] Cpe1Families,
        string[] Cpe1ScoredEpisodes,EurPairedCalibrationState[]? PairedCalibration,ResearchPlanSlots? PlanSlots,
        EurRealizedForecastError[]? RealizedForecastErrors,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        NativeLosslessResearchTrace<LedgerEvent>.Snapshot? CompactFacts=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        NativeLosslessResearchTrace<Ucp1CurvePoint>.Snapshot? CompactCurve=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        NativeEurCalibrationOutcome[]? ArchivedTransitionOutcomes=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        NativeFundedAdmissionCalibration.Error[]? FundedAdmissionErrors=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        Ucp1Checkpoint? CoreState=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        NativeOriginalDecisionMemory.Archive? OriginalMemory=null);

    internal string HistoricalEurCheckpoint()=>JsonSerializer.Serialize(CaptureHistoricalEurState(),NativeHistoricalCheckpointJson.Options);

    // V1 remains readable. V2 removes the archive -> Core -> wrapper text copies.
    internal void WriteHistoricalEurCheckpoint(System.IO.Stream destination,bool structured=false)
    {
        if(!structured)
        {
            JsonSerializer.Serialize(destination,CaptureHistoricalEurState(),NativeHistoricalCheckpointJson.Options);
            return;
        }
        using var writer=new Utf8JsonWriter(destination);
        NativeHistoricalCheckpointJson.WriteProperties(writer,CaptureHistoricalEurState(structured:true));
    }

    internal void WriteHistoricalEurCheckpoint(string path,bool structured=false)
    {
        string temporary=path+".tmp";
        using(var stream=new System.IO.FileStream(temporary,System.IO.FileMode.Create,System.IO.FileAccess.Write,System.IO.FileShare.None))
        {
            WriteHistoricalEurCheckpoint(stream,structured);stream.Flush(true);
        }
        System.IO.File.Move(temporary,path,true);
    }

    EurResearchState CaptureHistoricalEurState(bool structured=false)
    {
        if(!OwnerEur||FundingScenarioId is null||researchFork)
            throw new InvalidOperationException("EUR_HISTORICAL_CHECKPOINT_REPLAY_ONLY");
        var compactFacts=facts.SaveCompressed();var compactCurve=curve.SaveCompressed();
        if((compactFacts is null)!=(compactCurve is null))throw new InvalidOperationException("EUR_COMPACT_TRACE_PAIR");
        return new EurResearchState(structured?"EUR_RESEARCH_STATE_V2":EurResearchCheckpointVersion,
            structured?null:compactFacts is null?Checkpoint():Checkpoint(includeTrace:false),
            PolicyName,FundingScenarioId,LastObservationAt,eurHistory.Values.SelectMany(x=>x).ToArray(),
            eurOpportunities.ToArray(),eurDecisionActivity.ToArray(),eurMarginMaxima.Values.ToArray(),
            eurMarginExceedances.ToArray(),cpe1History.Select(x=>x.Value.ResearchState(x.Key)).ToArray(),
            cpe1ScoredEpisodes.ToArray(),UsePairedDistribution?pairedEurPayoff.Select(x=>
                new EurPairedCalibrationState(x.Key.Family,x.Key.Side,x.Value.Residuals)).ToArray():null,
            researchPlanOrder?.Checkpoint(),eurRealizedErrors.Count==0?null:eurRealizedErrors.Values.SelectMany(x=>x).ToArray(),
            compactFacts,compactCurve,archivedTransitionOutcomes,
            fundedAdmissionErrors.Count==0?null:fundedAdmissionErrors.ToArray(),
            structured?CaptureCoreState(compactFacts is null,includeOriginalArchive:false):null,
            structured?originalDecisionMemory.CaptureArchive():null);
    }

    internal static NativeUnifiedPortfolioEngine RestoreHistoricalEurCheckpoint(string checkpoint,long? initialCalibrationBefore=null)
    {
        var s=JsonSerializer.Deserialize<EurResearchState>(checkpoint,NativeHistoricalCheckpointJson.Options)
            ??throw new ArgumentException("EUR_HISTORICAL_CHECKPOINT_REQUIRED");
        return RestoreHistoricalEurState(s,initialCalibrationBefore);
    }
    internal static NativeUnifiedPortfolioEngine RestoreHistoricalEurCheckpoint(System.IO.Stream checkpoint,long? initialCalibrationBefore=null)
    {
        var s=JsonSerializer.Deserialize<EurResearchState>(checkpoint,NativeHistoricalCheckpointJson.Options)
            ??throw new ArgumentException("EUR_HISTORICAL_CHECKPOINT_REQUIRED");
        return RestoreHistoricalEurState(s,initialCalibrationBefore);
    }
    static NativeUnifiedPortfolioEngine RestoreHistoricalEurState(EurResearchState s,long? initialCalibrationBefore)
    {
        bool structured=s.Version=="EUR_RESEARCH_STATE_V2";
        if(!structured&&s.Version!=EurResearchCheckpointVersion||
            structured&&(s.CoreCheckpoint is not null||s.CoreState is null)||
            !structured&&(s.CoreCheckpoint is null||s.CoreState is not null||s.OriginalMemory is not null))
            throw new ArgumentException("EUR_HISTORICAL_CHECKPOINT_VERSION");
        var core=structured?s.CoreState!:JsonSerializer.Deserialize<Ucp1Checkpoint>(s.CoreCheckpoint!)
            ??throw new ArgumentException("UCP1_MISSING_CHECKPOINT");
        var book=new NativeUnifiedPortfolioEngine(core,s.PairedCalibration,s.PlanSlots,s.CompactFacts,s.CompactCurve,s.OriginalMemory);
        // Phase zero has a calibrated but unadvanced comparison book.
        // Only an authenticated replay boundary may establish its calibration horizon.
        long historyThrough=s.LastAt;
        bool initial=initialCalibrationBefore.HasValue&&s.LastAt==-1&&core.LastAt==-1&&
            core.EurCalibration is { } calibration;
        if(initial)
        {
            var fitted=core.EurCalibration!;
            if(fitted.ObservationThrough>=initialCalibrationBefore!.Value||
                core.Events.Length!=0||core.Trips.Length!=0||core.Curve.Length!=0||core.Plans.Count!=0||
                s.Opportunities.Length!=0||s.DecisionActivity.Length!=0||s.MarginMaxima.Length!=0||
                s.MarginExceedances.Length!=0||s.RealizedForecastErrors is {Length:>0}||s.FundedAdmissionErrors is {Length:>0})
                throw new ArgumentException("EUR_HISTORICAL_INITIAL_CALIBRATION_BOUNDARY");
            var original=fitted.Outcomes.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
            if(s.History.Length!=original.Count||s.History.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Count()!=original.Count||
                s.History.Any(x=>!original.TryGetValue(x.PositionId,out var row)||
                    JsonSerializer.Serialize(x)!=JsonSerializer.Serialize(row)))
                throw new ArgumentException("EUR_HISTORICAL_INITIAL_CALIBRATION_HISTORY");
            historyThrough=fitted.ObservationThrough;
        }
        if(!book.OwnerEur||book.researchFork||book.FundingScenarioId is null||
           book.FundingScenarioId!=s.FundingScenarioId||book.PolicyName!=s.Policy||
           book.LastObservationAt!=s.LastAt||
           s.History.Any(x=>x.AvailableAt>historyThrough)||
           s.Opportunities.Any(x=>x.At>s.LastAt)||
           s.DecisionActivity.Any(x=>x.At>s.LastAt)||
           s.MarginMaxima.Any(x=>x.At>s.LastAt)||s.MarginExceedances.Any(x=>x.At>s.LastAt))
        {
            throw new ArgumentException($"EUR_HISTORICAL_CHECKPOINT_IDENTITY_OR_CAUSALITY owner={book.OwnerEur} fork={book.researchFork} scenario={book.FundingScenarioId!=null&&book.FundingScenarioId==s.FundingScenarioId} policy={book.PolicyName==s.Policy} clock={book.LastObservationAt==s.LastAt} last={s.LastAt} historyThrough={historyThrough} futureHistory={s.History.Count(x=>x.AvailableAt>historyThrough)} futureOpportunities={s.Opportunities.Count(x=>x.At>s.LastAt)} futureActivity={s.DecisionActivity.Count(x=>x.At>s.LastAt)} futureMarginMax={s.MarginMaxima.Count(x=>x.At>s.LastAt)} futureMarginExceedances={s.MarginExceedances.Count(x=>x.At>s.LastAt)}");
        }
        if(initial)Console.WriteLine($"EUR_HISTORICAL_INITIAL_CALIBRATION_VERIFIED through={historyThrough} before={initialCalibrationBefore} labels={s.History.Length}");
        if(s.RealizedForecastErrors is { } realized)
        {
            if(book.eurDevelopmentProfile?.UseRealizedForecastFeedback!=true||realized.Any(e=>e.AvailableAt>s.LastAt))
                throw new ArgumentException("EUR_HISTORICAL_CHECKPOINT_FORECAST_ERRORS");
            foreach(var error in realized)book.RememberEurForecastError(error);
        }
        if(s.FundedAdmissionErrors is { } funded)
        {
            if(book.eurDevelopmentProfile?.UseFundedAdmissionCalibration!=true||
                funded.Any(e=>e.AvailableAt>s.LastAt||e.Side is not (-1 or 1)||e.PositiveError is < -1m or >1m))
                throw new ArgumentException("EUR_FUNDED_ADMISSION_FEEDBACK_CHECKPOINT");
            book.fundedAdmissionErrors.AddRange(funded);
        }
        if(s.ArchivedTransitionOutcomes is { } archive)book.InstallArchivedTransitionOutcomes(archive);
        if(book.eurDevelopmentProfile?.UseArchivedTransitionOutcomes==true&&book.PolicyName==EurGeneralProbe&&s.ArchivedTransitionOutcomes is null)
            throw new ArgumentException("ARCHIVED_TRANSITION_CHECKPOINT_REQUIRED");
        book.eurHistory.Clear();
        foreach(var row in s.History)book.AddEurOutcome(row);
        book.eurOpportunities.Clear();
        book.eurOpportunities.AddRange(s.Opportunities);
        book.eurDecisionActivity.Clear();
        book.eurDecisionActivity.AddRange(s.DecisionActivity);
        book.eurMarginMaxima.Clear();
        foreach(var row in s.MarginMaxima)book.eurMarginMaxima.Add(row.Phase,row);
        book.eurMarginExceedances.Clear();
        book.eurMarginExceedances.AddRange(s.MarginExceedances);
        book.cpe1History.Clear();
        foreach(var family in s.Cpe1Families)
        {
            if(!family.FundingAware||family.Settled<family.GrossReturns.Length||family.Winners>family.Settled)
                throw new ArgumentException("EUR_HISTORICAL_CHECKPOINT_FAMILY_HISTORY");
            book.cpe1History.Add(family.Family,new Cpe1FamilyHistory(family));
        }
        book.cpe1ScoredEpisodes.Clear();
        foreach(var id in s.Cpe1ScoredEpisodes)
            if(!book.cpe1ScoredEpisodes.Add(id))throw new ArgumentException("EUR_HISTORICAL_CHECKPOINT_DUPLICATE_EPISODE");
        return book;
    }
}
