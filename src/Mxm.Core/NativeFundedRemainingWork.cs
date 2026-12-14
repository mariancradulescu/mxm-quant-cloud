using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;

// Research checkpoints only. These are not a dependency of the native product.
public static partial class NativeFundedActionResearch
{
    internal sealed record RemainingSeed(NativeFundedActionOffer Offer,string InitialBookIdentity,
        decimal InitialCashEur,int HeldBefore,int PendingBefore);
    internal sealed record RemainingSeedSlice(string CostScenario,long SourceStart,long SourceEnd,
        int FirstFrameIndex,int NextFrameIndex,int ObservationClocks,int HeldOfferAppearances,
        string PilotCheckpoint,RemainingSeed[] Offers,Dictionary<string,string> Seeds,bool Complete,
        LedgerSummary PilotBook,LedgerEvent[] EventsInSlice,Ucp1CurvePoint[] CurveInSlice);

    // No counterfactual work is performed here. The pilot has exactly one
    // continuous common book, carried across operational frame slices.
    internal static RemainingSeedSlice GenerateRemainingSeeds(Ucp1Frame[] frames,long start,long end,
        string cost,int frameBudget,RemainingSeedSlice? previous=null)
    {
        if(!CompleteClock(frames,start,end)||frameBudget<1||cost is not ("CENTRAL" or "ADVERSE"))
            throw new ArgumentException("REMAINING_SEEDS_SOURCE_SCOPE");
        int first=previous?.NextFrameIndex??0;
        if(previous is not null&&(previous.CostScenario!=cost||previous.SourceStart!=start||
            previous.SourceEnd!=end||previous.Complete||first<1||first>=frames.Length))
            throw new ArgumentException("REMAINING_SEEDS_CONTINUATION_SCOPE");
        if(previous is not null)
        {
            var state=System.Text.Json.JsonSerializer.Deserialize<Ucp1Checkpoint>(previous.PilotCheckpoint)
                ??throw new ArgumentException("REMAINING_SEEDS_PILOT_MISSING");
            if(state.LastAt!=frames[first-1].At||state.Policy!=NativeStructuralOpportunity.Prefix+
                NativeFundedActionValue.GeneralFirst+(cost=="CENTRAL"?"":"_ADVERSE"))
                throw new ArgumentException("REMAINING_SEEDS_PILOT_CHRONOLOGY");
        }
        var engine=previous is null?Pilot(cost=="CENTRAL"?"":"_ADVERSE",generalized:true):
            NativeUnifiedPortfolioEngine.Restore(previous.PilotCheckpoint);
        var seeds=new Dictionary<string,string>(StringComparer.Ordinal);var offers=new List<RemainingSeed>();
        int observations=previous?.ObservationClocks??0,appearances=previous?.HeldOfferAppearances??0;
        int next=first;long through=Math.Min((long)frames.Length,(long)first+frameBudget);
        for(;next<through;next++)
        {
            var frame=frames[next];
            if(frame.At%Hour!=NativeIntegratedEconomicPolicy.ClockOffsetMs||
                !frame.Markets.Any(NativeStructuralOpportunity.ContextReady))
            {engine.Advance(frame);continue;}
            observations++;
            string checkpoint=engine.ActionForkCheckpoint(),identity=NativeActionTargets.Hash(checkpoint);
            var before=engine.ModelSummary;var probe=new NativeFundedActionProbe();Observe(engine,frame,probe);
            foreach(var offer in probe.Available.Where(x=>x.Kind==NativeFundedActionValue.Close).OrderBy(x=>x.Key,StringComparer.Ordinal))
            {
                appearances++;
                if(!seeds.TryAdd(identity,checkpoint)&&seeds[identity]!=checkpoint)
                    throw new InvalidOperationException("REMAINING_SEEDS_HASH_CONFLICT");
                offers.Add(new(offer,identity,before.CashEur,before.OpenPositions,before.PendingIntents));
            }
        }
        // Financial/decision state continues exactly; diagnostic events and
        // curve are archived once in this slice instead of being copied into
        // every later pilot checkpoint. This is not a research-fork projection.
        return new(cost,start,end,first,next,observations,appearances,
            engine.ActionForkCheckpoint(suppressResearchTrace:false),offers.ToArray(),seeds,next==frames.Length,
            engine.ModelSummary,engine.OriginalModelEvents,engine.CommonBookEquityPath);
    }

    // Opt-in research evidence sampled directly from the native common book.
    // These are not continuous intrainterval extrema or transportable scenarios.
    internal sealed record RemainingObservedSample(long At,decimal ResidualUnits,LedgerSummary Book,
        LedgerPosition[] Held,LedgerEvent[] Pending,LedgerClosedFragment[] NewSettlements,
        LedgerClosedFundingSettlement[] NewClosedFunding,NativeFundingCapital? FundingCapital,
        bool RecordedFundingChargeAuthorityKnown,bool HeldSourcePathComplete)
    {
        // This is a source-path diagnostic, not full monetary interval coverage.
        public string[]? IntervalExposureSymbols {get;init;}
        public bool IntraframeEventRosterObserved {get;init;}
        public bool ContinuousIntervalCertified=>false;
        public bool CurrentDecisionAuthorityTransferQualified=>false;
    }
    internal sealed record RemainingGapWitness(long At,decimal ResidualUnits,string[] IntervalExposureSymbols,
        string[] TerminalPlanSymbols,string[] MissingIntegratedPaths,bool HeldLiquidationEquityUnknown);
    internal sealed record RemainingWorkChunk(decimal[] Volumes,string[]? Checkpoints,
        int LastIndex,bool Flat,bool Gap,bool Risk,string? Failure)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public RemainingObservedSample[]? ObservedPath {get;init;}
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public RemainingGapWitness? FirstGapWitness {get;init;}
    }
    internal sealed record RemainingWork(string InitialBookIdentity,string SeedCheckpoint,NativeFundedActionOffer Offer,
        int FirstFrameIndex,long UntilExclusive,decimal ContractAlternatives,decimal Units,int OldFragments,int OldTrips,
        int ConcurrentLimit,RemainingWorkChunk[] Chunks,string Status,long? AvailableAt,RemainingBranch[] Branches,
        long AdvancedFrames=0)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool CaptureObservedPath {get;init;}
        public bool Complete=>Status!="PENDING_EXACT_CONTINUATION";
        public bool ContinuousDrawdownCertified=>false;
        public bool PortfolioPolicyQualified=>false;
    }

    internal static RemainingWork BeginRemainingWork(string checkpoint,NativeFundedActionOffer offer,
        Ucp1Frame[] frames,int first,long untilExclusive,int concurrentLimit,int totalLimit,bool captureObservedPath=false)
    {
        if(first<0||first>=frames.Length||frames[first].At!=offer.At||offer.Kind!=NativeFundedActionValue.Close||
            untilExclusive<=offer.At||concurrentLimit<2||totalLimit<concurrentLimit)
            throw new ArgumentException("REMAINING_WORK_SCOPE");
        string identity=NativeActionTargets.Hash(checkpoint);var engine=NativeUnifiedPortfolioEngine.Restore(checkpoint);
        var held=engine.ModelHeldPosition(offer.Key);var market=frames[first].Markets.SingleOrDefault(x=>x.Symbol==offer.Symbol);
        RemainingWork No(string status,decimal count=0)=>new(identity,checkpoint,offer,first,untilExclusive,count,
            held?.Units??0m,0,0,concurrentLimit,Array.Empty<RemainingWorkChunk>(),status,null,Array.Empty<RemainingBranch>());
        if(held is null||held.Symbol!=offer.Symbol||held.Side!=offer.Side||held.EntryAt>=offer.At||
            market is null||engine.ModelSummary.OrdersEnabled)return No("HELD_FORK_IDENTITY_UNSUPPORTED");
        decimal units=held.Units,min=market.Contract.MinimumUnits,step=market.Contract.VolumeStepUnits;
        if(min<=0||step<=0||units<min||units/step!=decimal.Truncate(units/step))return No("HELD_FORK_CONTRACT_UNSUPPORTED");
        decimal minSteps=decimal.Ceiling(min/step),lastStep=units/step-minSteps;
        decimal count=2m+Math.Max(0m,lastStep-minSteps+1m);
        if(count>totalLimit)return No("EXPLICIT_RESOURCE_LIMIT_FULL_VOLUME_DOMAIN_NOT_RUN",count);
        var volumes=new List<decimal>{0m};
        for(decimal s=minSteps;s<=lastStep;s++)volumes.Add(s*step);
        volumes.Add(units);
        return new(identity,engine.ActionForkCheckpoint(),offer,first,untilExclusive,count,units,
            engine.ModelClosedFragments().Length,engine.CompleteModelTrips.Length,concurrentLimit,
            volumes.Chunk(concurrentLimit).Select(v=>new RemainingWorkChunk(v,null,first-1,false,false,false,null)).ToArray(),
            "PENDING_EXACT_CONTINUATION",null,Array.Empty<RemainingBranch>()){CaptureObservedPath=captureObservedPath};
    }

    // Each call advances at most frameBudget chunk-frames. Inherited engines,
    // causal memory, funding and risk survive serialization at every boundary.
    // No branch or contract volume is removed to meet the operational budget.
    internal static bool RemainingIntervalSourcePathsKnown(string[] exposureSymbols,Ucp1Frame frame)
        =>exposureSymbols.Length>0&&exposureSymbols.All(symbol=>
            frame.Markets.Any(m=>m.Symbol==symbol&&m.Integrated?.Path?.Complete==true));

    internal static string[] MissingRemainingIntervalPaths(string[] exposureSymbols,string[] terminalPlanSymbols,Ucp1Frame frame)
        =>exposureSymbols.Concat(terminalPlanSymbols).Distinct(StringComparer.Ordinal)
            .Where(symbol=>!frame.Markets.Any(m=>m.Symbol==symbol&&m.Integrated?.Path?.Complete==true))
            .OrderBy(symbol=>symbol,StringComparer.Ordinal).ToArray();

    internal static RemainingWork AdvanceRemainingWork(RemainingWork state,Ucp1Frame[] frames,
        IReadOnlyDictionary<string,NativeObservedContractTerms> contracts,int frameBudget)
    {
        if(frameBudget<1||state.FirstFrameIndex<0||state.FirstFrameIndex>=frames.Length||
            frames[state.FirstFrameIndex].At!=state.Offer.At||state.ConcurrentLimit<2||
            state.UntilExclusive<=state.Offer.At)
            throw new ArgumentException("REMAINING_WORK_CONTINUATION_SCOPE");
        if(state.Complete)return state;
        if(state.Chunks.Length==0||state.Chunks.Any(c=>c.Volumes.Length<1||c.Volumes.Length>state.ConcurrentLimit||
            c.LastIndex<state.FirstFrameIndex-1||c.LastIndex>=frames.Length||
            (c.Checkpoints is null)!=(c.LastIndex==state.FirstFrameIndex-1)||
            c.Checkpoints is not null&&c.Checkpoints.Length!=c.Volumes.Length)||
            state.Chunks.Sum(c=>c.Volumes.Length)!=state.ContractAlternatives)
            throw new ArgumentException("REMAINING_WORK_CHECKPOINT_DOMAIN");
        var chunks=state.Chunks.ToArray();long advanced=state.AdvancedFrames;
        RemainingWork Done(string status,long? at=null,RemainingBranch[]? branches=null)=>state with
            {Chunks=chunks,Status=status,AvailableAt=at,Branches=branches??Array.Empty<RemainingBranch>(),AdvancedFrames=advanced};
        // A sticky witness can never be cleared by advancing the same source.
        // This is a research-label feasibility stop, not an economic exit:
        // retain all volume alternatives and observed checkpoints, but make
        // no claim about the unobserved suffix or its maturity/risk.
        string? IrreversibleRefusal()=>chunks.Any(c=>c.Risk)
            ?"REMAINING_FORK_EARLY_SAMPLED_RISK_BREACH":
            chunks.Any(c=>c.Gap)?"REMAINING_FORK_EARLY_PATH_UNSUPPORTED":null;
        while(true)
        {
            if(chunks.Any(c=>c.Failure=="REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE"))
                return Done("REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE");
            if(IrreversibleRefusal() is string refusal)return Done(refusal);
            bool failure=chunks.Any(c=>c.Failure is not null);
            int frontier=Math.Max(state.FirstFrameIndex,chunks.Max(c=>c.LastIndex));
            int selected=Array.FindIndex(chunks,c=>c.Failure is null&&
                (failure?c.Checkpoints is null:!c.Flat||c.LastIndex<frontier));
            if(selected<0)break;
            if(frameBudget==0)return Done("PENDING_EXACT_CONTINUATION");
            var chunk=chunks[selected];bool initial=chunk.Checkpoints is null;
            var engines=(initial?chunk.Volumes.Select(_=>NativeUnifiedPortfolioEngine.Restore(state.SeedCheckpoint)):
                chunk.Checkpoints!.Select(NativeUnifiedPortfolioEngine.Restore)).ToArray();
            if(state.CaptureObservedPath&&(!initial&&chunk.ObservedPath is null||
                initial&&chunk.ObservedPath is not null))
                throw new ArgumentException("REMAINING_OBSERVED_PATH_CONTINUATION");
            var observed=state.CaptureObservedPath?new List<RemainingObservedSample>(
                chunk.ObservedPath??Array.Empty<RemainingObservedSample>()):null;
            var probes=chunk.Volumes.Select(v=>new NativeFundedActionProbe
                {RemainingPosition=state.Offer.Key,RemainingResidualUnits=v}).ToArray();
            bool gap=chunk.Gap,risk=chunk.Risk,flat=chunk.Flat;string? problem=null;
            var firstGap=chunk.FirstGapWitness;
            int i=chunk.LastIndex+1,last=chunk.LastIndex;
            for(;i<frames.Length&&frames[i].At<state.UntilExclusive&&frameBudget>0;i++)
            {
                var frame=frames[i];flat=true;frameBudget--;advanced++;last=i;
                for(int j=0;j<engines.Length;j++)
                {
                    var engine=engines[j];var probe=probes[j];
                    int beforeFragments=observed is null?0:engine.ModelClosedFragments().Length;
                    int beforeFunding=observed is null?0:engine.ModelClosedFundingSettlements().Length;
                    if(observed is not null&&initial&&i==state.FirstFrameIndex)
                        observed.Add(engine.CaptureRemainingObservedSample(chunk.Volumes[j],beforeFragments,beforeFunding,null,false));
                    // Track every native ledger fact during this frame, including a
                    // pending request that disappears before the final snapshot.
                    // Feasibility always consumes the roster; optional sample
                    // capture cannot change the path gate or economic outcome.
                    var intervalSymbols=engine.BeginRemainingIntervalObservation();
                    var result=initial&&i==state.FirstFrameIndex?Observe(engine,frame,probe):engine.Advance(frame);
                    var symbols=engine.EndRemainingIntervalObservation(intervalSymbols);
                    if(observed is not null)
                    {
                        observed.Add(engine.CaptureRemainingObservedSample(chunk.Volumes[j],beforeFragments,beforeFunding,
                            result.FundingCapital,RemainingIntervalSourcePathsKnown(symbols,frame)) with{
                            IntervalExposureSymbols=symbols,IntraframeEventRosterObserved=true});
                    }
                    if(initial&&i==state.FirstFrameIndex&&(!probe.RemainingInterventionObserved||
                        !probe.Available.Any(x=>x.Kind==state.Offer.Kind&&x.Key==state.Offer.Key)))
                        problem="REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE";
                    flat&=result.Held+result.Pending==0;
                    var terminalPlans=engine.ActiveSymbols;
                    var missing=MissingRemainingIntervalPaths(symbols,terminalPlans,frame);
                    bool unknownEquity=result.Held>0&&result.ModelBook.LiquidationEquityEur is null;
                    if(unknownEquity||missing.Length>0)
                    {
                        firstGap??=new(frame.At,chunk.Volumes[j],symbols,terminalPlans,missing,unknownEquity);
                        gap=true;
                    }
                    risk|=result.ModelBook.MaximumSampledDrawdown>=.30m;
                }
                // Finish the current simultaneous frame across the chunk,
                // preserve its exact native checkpoints, then stop the
                // infeasible label domain before any further frame.
                if(problem is not null||gap||risk||flat&&i>=frontier)break;
            }
            if(problem is null&&!gap&&!risk&&!flat&&(last==frames.Length-1||
                last+1<frames.Length&&frames[last+1].At>=state.UntilExclusive))problem="RIGHT_CENSORED";
            chunks[selected]=new(chunk.Volumes,engines.Select(x=>x.Checkpoint()).ToArray(),last,flat,gap,risk,problem)
                {ObservedPath=observed?.ToArray(),FirstGapWitness=firstGap};
        }
        if(chunks.Any(c=>c.Failure=="REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE"))return Done("REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE");
        if(chunks.Any(c=>c.Failure is not null))return Done("RIGHT_CENSORED");
        if(chunks.Any(c=>c.Risk))return Done("REMAINING_FORK_SAMPLED_RISK_BREACH");
        if(chunks.Any(c=>c.Gap))return Done("REMAINING_FORK_PATH_OR_FUNDING_UNSUPPORTED");
        if(chunks.Any(c=>!c.Flat)||chunks.Select(c=>c.LastIndex).Distinct().Count()!=1)
            throw new InvalidOperationException("REMAINING_WORK_COMMON_MATURITY");
        var results=new List<RemainingBranch>();string? firstFailure=null;
        foreach(var chunk in chunks)
        for(int j=0;j<chunk.Volumes.Length;j++)
        {
            var engine=NativeUnifiedPortfolioEngine.Restore(chunk.Checkpoints![j]);
            if(engine.CompleteModelTrips.Skip(state.OldTrips).Any(t=>t.CrossedUnknownHistory||
                !contracts.TryGetValue(t.Symbol,out var contract)||NativeStructuralResearch.FinancingUnverified(t,contract)))
                return Done("REMAINING_FORK_PATH_OR_FUNDING_UNSUPPORTED");
            var fragments=engine.ModelClosedFragments().Skip(state.OldFragments).ToArray();
            var managed=fragments.Where(f=>f.PositionId==state.Offer.Key).ToArray();
            if(managed.Sum(f=>f.Units)!=state.Units){firstFailure??="REMAINING_FORK_VOLUME_NOT_RECONCILED";continue;}
            decimal residual=chunk.Volumes[j],requested=state.Units-residual;
            string reason=residual==0m?"MODEL_UNTRANSMITTED_INTEGRATED_RESEARCH_REMAINING_CLOSE":
                "MODEL_UNTRANSMITTED_"+NativeSimulatedCloseLifecycle.ResearchRemainingReduction;
            bool confirmed=requested==0m||managed.Any(f=>f.Units==requested&&f.ClosedAt>state.Offer.At&&
                f.ClosedAt<=state.Offer.At+NativeSimulatedCloseLifecycle.ModelCloseResponseWindowMs&&f.Reason==reason);
            if(!confirmed){firstFailure??="REMAINING_FORK_REQUEST_NOT_CONFIRMED";continue;}
            var summary=engine.ModelSummary;
            results.Add(new(residual,summary.CashEur,managed.Sum(f=>f.NetEur),
                fragments.Where(f=>f.PositionId!=state.Offer.Key).Sum(f=>f.NetEur),summary.EventChainHash,
                summary.MaximumSampledDrawdown,confirmed));
        }
        if(firstFailure is not null)return Done(firstFailure);
        var reference=results[0];
        if(results.Any(b=>Math.Abs((b.FinalCashEur-reference.FinalCashEur)-
            (b.ManagedNetEur-reference.ManagedNetEur+b.OtherPortfolioNetEur-reference.OtherPortfolioNetEur))>1e-12m))
            return Done("REMAINING_FORK_COMMON_MONEY_BRIDGE_UNSUPPORTED");
        return Done("SETTLED_MATCHED_COMMON_BOOK",frames[chunks[0].LastIndex].At,results.ToArray());
    }
}
