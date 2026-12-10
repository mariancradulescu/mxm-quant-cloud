using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Mxm.Core;

public static partial class NativeFundedActionResearch
{
    const long Day = NativeCompletePolicy.Day;
    const long Week = NativeCompletePolicy.Week;
    const long Hour = 3_600_000L;
    const long EpochMonday = 4 * Day;
    public static readonly long Start = new DateTimeOffset(2026, 11, 23, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    public static readonly long FitEnd = Start + 6 * Week;
    public static readonly long CalibrationStart = FitEnd + Week;
    public static readonly long CalibrationEnd = CalibrationStart + 2 * Week;
    public static readonly long EvaluationStart = CalibrationEnd + Week;
    public static readonly long End = EvaluationStart + 4 * Week;
    public static readonly IReadOnlyList<string> Universe = Array.AsReadOnly(new[]
        { "EURUSD", "GBPUSD", "XAUUSD", "SpotBrent", "US500", "AAPL.US" });

    // Raw settled alternatives; not projected future quotes or independently funded trades.
    internal sealed record RemainingBranch(decimal ResidualUnits,decimal FinalCashEur,
        decimal ManagedNetEur,decimal OtherPortfolioNetEur,string EventChainHash,
        decimal MaximumSampledDrawdown,bool RequestedFragmentConfirmed);
    internal sealed record RemainingBatch(string InitialBookIdentity,long DecisionAt,long? AvailableAt,
        string Status,decimal ContractAlternatives,RemainingBranch[] Branches)
    {
        public bool ContinuousDrawdownCertified=>false;
        public bool PortfolioPolicyQualified=>false;
    }

    // Existing funded-action fork, same inherited ledger in every alternative.
    // Normal protection and other admissions continue; censoring is not an exit.
    internal static RemainingBatch PairedRemaining(string checkpoint,NativeFundedActionOffer offer,
        Ucp1Frame[] frames,int first,IReadOnlyDictionary<string,NativeObservedContractTerms> contracts,
        long untilExclusive,int maximumAlternatives,int? maximumTotalAlternatives=null)
    {
        int totalLimit=maximumTotalAlternatives??maximumAlternatives;
        if(first<0||first>=frames.Length||offer.Kind!=NativeFundedActionValue.Close||
            frames[first].At!=offer.At||untilExclusive<=offer.At||maximumAlternatives<2||totalLimit<maximumAlternatives)
            throw new ArgumentException("REMAINING_FORK_SCOPE");
        string identity=NativeActionTargets.Hash(checkpoint);
        RemainingBatch No(string status,decimal count=0m)=>new(identity,offer.At,null,status,count,Array.Empty<RemainingBranch>());
        var seed=NativeUnifiedPortfolioEngine.Restore(checkpoint);
        var position=seed.ModelHeldPosition(offer.Key);
        var market=frames[first].Markets.SingleOrDefault(m=>m.Symbol==offer.Symbol);
        if(position is null||position.Symbol!=offer.Symbol||position.Side!=offer.Side||market is null||
            position.EntryAt>=offer.At||seed.ModelSummary.OrdersEnabled)return No("HELD_FORK_IDENTITY_UNSUPPORTED");
        decimal units=position.Units,min=market.Contract.MinimumUnits,step=market.Contract.VolumeStepUnits;
        if(min<=0m||step<=0m||units<min||units/step!=decimal.Truncate(units/step))
            return No("HELD_FORK_CONTRACT_UNSUPPORTED");
        decimal minSteps=decimal.Ceiling(min/step),lastStep=units/step-minSteps;
        decimal count=2m+Math.Max(0m,lastStep-minSteps+1m);
        if(count>totalLimit)return No("EXPLICIT_RESOURCE_LIMIT_FULL_VOLUME_DOMAIN_NOT_RUN",count);
        var volumes=new List<decimal>{0m};
        for(decimal s=minSteps;s<=lastStep;s++)volumes.Add(s*step);
        volumes.Add(units);
        string fork=seed.ActionForkCheckpoint();
        int oldFragments=seed.ModelClosedFragments().Length,oldTrips=seed.CompleteModelTrips.Length;
        if(count>maximumAlternatives)
            return PairedRemainingChunked(identity,offer,frames,first,contracts,untilExclusive,maximumAlternatives,
                count,volumes,units,fork,oldFragments,oldTrips);
        var branches=volumes.Select(u=>(Residual:u,Engine:NativeUnifiedPortfolioEngine.Restore(fork),
            Probe:new NativeFundedActionProbe{RemainingPosition=offer.Key,RemainingResidualUnits=u})).ToArray();
        bool gap=false,risk=false;
        for(int i=first;i<frames.Length&&frames[i].At<untilExclusive;i++)
        {
            var frame=frames[i];bool flat=true;
            foreach(var b in branches)
            {
                var result=i==first?Observe(b.Engine,frame,b.Probe):b.Engine.Advance(frame);
                if(i==first&&(!b.Probe.RemainingInterventionObserved||
                    !b.Probe.Available.Any(x=>x.Kind==offer.Kind&&x.Key==offer.Key)))
                    return No("REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE",count);
                flat&=result.Held+result.Pending==0;
                gap|=result.Held>0&&result.ModelBook.LiquidationEquityEur is null||
                    b.Engine.ActiveSymbols.Any(symbol=>!frame.Markets.Any(m=>m.Symbol==symbol&&m.Integrated?.Path?.Complete==true));
                risk|=result.ModelBook.MaximumSampledDrawdown>=.30m;
            }
            if(!flat)continue;
            if(risk)return No("REMAINING_FORK_SAMPLED_RISK_BREACH",count);
            if(gap||branches.Any(b=>b.Engine.CompleteModelTrips.Skip(oldTrips).Any(t=>t.CrossedUnknownHistory||
                !contracts.TryGetValue(t.Symbol,out var contract)||NativeStructuralResearch.FinancingUnverified(t,contract))))
                return No("REMAINING_FORK_PATH_OR_FUNDING_UNSUPPORTED",count);
            var results=new List<RemainingBranch>();
            foreach(var b in branches)
            {
                var fragments=b.Engine.ModelClosedFragments().Skip(oldFragments).ToArray();
                var managed=fragments.Where(f=>f.PositionId==offer.Key).ToArray();
                if(managed.Sum(f=>f.Units)!=units)return No("REMAINING_FORK_VOLUME_NOT_RECONCILED",count);
                decimal requested=units-b.Residual;
                string reason=b.Residual==0m?"MODEL_UNTRANSMITTED_INTEGRATED_RESEARCH_REMAINING_CLOSE":
                    "MODEL_UNTRANSMITTED_"+NativeSimulatedCloseLifecycle.ResearchRemainingReduction;
                bool confirmed=requested==0m||managed.Any(f=>f.Units==requested&&f.ClosedAt>offer.At&&
                    f.ClosedAt<=offer.At+NativeSimulatedCloseLifecycle.ModelCloseResponseWindowMs&&f.Reason==reason);
                if(!confirmed)return No("REMAINING_FORK_REQUEST_NOT_CONFIRMED",count);
                var end=b.Engine.ModelSummary;
                results.Add(new(b.Residual,end.CashEur,managed.Sum(f=>f.NetEur),
                    fragments.Where(f=>f.PositionId!=offer.Key).Sum(f=>f.NetEur),end.EventChainHash,
                    end.MaximumSampledDrawdown,confirmed));
            }
            var reference=results[0];
            if(results.Any(b=>Math.Abs((b.FinalCashEur-reference.FinalCashEur)-
                (b.ManagedNetEur-reference.ManagedNetEur+b.OtherPortfolioNetEur-reference.OtherPortfolioNetEur))>1e-12m))
                return No("REMAINING_FORK_COMMON_MONEY_BRIDGE_UNSUPPORTED",count);
            return new(identity,offer.At,frame.At,"SETTLED_MATCHED_COMMON_BOOK",count,results.ToArray());
        }
        return No("RIGHT_CENSORED",count);
    }

    // Research-only bounded concurrent volume domain. Each chunk advances to
    // its next common flat clock, then lagging chunks resume from their exact
    // checkpoint until the earliest globally common flat clock is found.
    // No independent maturity, no branch truncation, no artificial exit.
    // Checkpoint strings are retained for the registered total domain; only
    // one chunk's live engines are materialized at a time.
    sealed record RemainingChunk(decimal[] Volumes,string[]? Checkpoints,int LastIndex,
        bool Gap,bool Risk,string? Failure);

    static RemainingBatch PairedRemainingChunked(string identity,NativeFundedActionOffer offer,
        Ucp1Frame[] frames,int first,IReadOnlyDictionary<string,NativeObservedContractTerms> contracts,
        long untilExclusive,int maximumConcurrent,decimal count,List<decimal> volumes,
        decimal units,string fork,int oldFragments,int oldTrips)
    {
        RemainingBatch No(string status)=>new(identity,offer.At,null,status,count,Array.Empty<RemainingBranch>());
        RemainingChunk AdvanceChunk(RemainingChunk state,int frontier)
        {
            bool initial=state.Checkpoints is null;
            var engines=(initial?state.Volumes.Select(_=>NativeUnifiedPortfolioEngine.Restore(fork)):
                state.Checkpoints!.Select(x=>NativeUnifiedPortfolioEngine.Restore(x))).ToArray();
            var probes=state.Volumes.Select(u=>new NativeFundedActionProbe{RemainingPosition=offer.Key,RemainingResidualUnits=u}).ToArray();
            bool gap=state.Gap,risk=state.Risk;
            for(int i=state.LastIndex+1;i<frames.Length&&frames[i].At<untilExclusive;i++)
            {
                var frame=frames[i];bool flat=true;
                for(int j=0;j<engines.Length;j++)
                {
                    var engine=engines[j];var probe=probes[j];
                    var result=initial&&i==first?Observe(engine,frame,probe):engine.Advance(frame);
                    if(initial&&i==first&&(!probe.RemainingInterventionObserved||
                        !probe.Available.Any(x=>x.Kind==offer.Kind&&x.Key==offer.Key)))
                        return state with{Failure="REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE"};
                    flat&=result.Held+result.Pending==0;
                    gap|=result.Held>0&&result.ModelBook.LiquidationEquityEur is null||
                        engine.ActiveSymbols.Any(symbol=>!frame.Markets.Any(m=>m.Symbol==symbol&&m.Integrated?.Path?.Complete==true));
                    risk|=result.ModelBook.MaximumSampledDrawdown>=.30m;
                }
                if(flat&&i>=frontier)
                {
                    // Full state, not a second asResearchFork projection:
                    // any causally accumulated decision memory must survive.
                    return new(state.Volumes,engines.Select(x=>x.Checkpoint()).ToArray(),i,gap,risk,null);
                }
            }
            return state with{Failure="RIGHT_CENSORED",Gap=gap,Risk=risk};
        }
        var chunks=volumes.Chunk(maximumConcurrent).Select(v=>new RemainingChunk(v,null,first-1,false,false,null))
            .Select(v=>AdvanceChunk(v,first)).ToArray();
        // Preserve the original first-frame intervention rejection priority,
        // even if an earlier chunk already exhausted its maturity horizon.
        if(chunks.Any(x=>x.Failure=="REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE"))
            return No("REMAINING_FORK_INTERVENTION_NOT_ADMISSIBLE");
        if(chunks.Any(x=>x.Failure is not null))return No("RIGHT_CENSORED");
        while(true)
        {
            int frontier=chunks.Max(x=>x.LastIndex);
            if(chunks.All(x=>x.LastIndex==frontier))break;
            for(int i=0;i<chunks.Length;i++)
            {
                if(chunks[i].LastIndex==frontier)continue;
                chunks[i]=AdvanceChunk(chunks[i],frontier);
                if(chunks[i].Failure is not null)return No(chunks[i].Failure!);
                frontier=Math.Max(frontier,chunks[i].LastIndex);
            }
        }
        if(chunks.Any(x=>x.Risk))return No("REMAINING_FORK_SAMPLED_RISK_BREACH");
        if(chunks.Any(x=>x.Gap))return No("REMAINING_FORK_PATH_OR_FUNDING_UNSUPPORTED");
        var results=new List<RemainingBranch>();string? firstFailure=null;
        foreach(var chunk in chunks)
        {
            for(int i=0;i<chunk.Volumes.Length;i++)
            {
                var engine=NativeUnifiedPortfolioEngine.Restore(chunk.Checkpoints![i]);
                if(engine.CompleteModelTrips.Skip(oldTrips).Any(t=>t.CrossedUnknownHistory||
                    !contracts.TryGetValue(t.Symbol,out var contract)||NativeStructuralResearch.FinancingUnverified(t,contract)))
                    return No("REMAINING_FORK_PATH_OR_FUNDING_UNSUPPORTED");
                // All branches' funding checks precede any volume/confirmation
                // failure in the original algorithm. Keep that precedence.
                var residual=chunk.Volumes[i];
                var fragments=engine.ModelClosedFragments().Skip(oldFragments).ToArray();
                var managed=fragments.Where(f=>f.PositionId==offer.Key).ToArray();
                if(managed.Sum(f=>f.Units)!=units)
                {firstFailure??="REMAINING_FORK_VOLUME_NOT_RECONCILED";continue;}
                decimal requested=units-residual;
                string reason=residual==0m?"MODEL_UNTRANSMITTED_INTEGRATED_RESEARCH_REMAINING_CLOSE":
                    "MODEL_UNTRANSMITTED_"+NativeSimulatedCloseLifecycle.ResearchRemainingReduction;
                bool confirmed=requested==0m||managed.Any(f=>f.Units==requested&&f.ClosedAt>offer.At&&
                    f.ClosedAt<=offer.At+NativeSimulatedCloseLifecycle.ModelCloseResponseWindowMs&&f.Reason==reason);
                if(!confirmed){firstFailure??="REMAINING_FORK_REQUEST_NOT_CONFIRMED";continue;}
                var end=engine.ModelSummary;
                results.Add(new(residual,end.CashEur,managed.Sum(f=>f.NetEur),
                    fragments.Where(f=>f.PositionId!=offer.Key).Sum(f=>f.NetEur),end.EventChainHash,
                    end.MaximumSampledDrawdown,confirmed));
            }
        }
        if(firstFailure is not null)return No(firstFailure);
        var reference=results[0];
        if(results.Any(b=>Math.Abs((b.FinalCashEur-reference.FinalCashEur)-
            (b.ManagedNetEur-reference.ManagedNetEur+b.OtherPortfolioNetEur-reference.OtherPortfolioNetEur))>1e-12m))
            return No("REMAINING_FORK_COMMON_MONEY_BRIDGE_UNSUPPORTED");
        return new(identity,offer.At,frames[chunks[0].LastIndex].At,"SETTLED_MATCHED_COMMON_BOOK",count,results.ToArray());
    }

    // Resume only whole contract domains refused by the original operational
    // 64-branch budget. Seeds and monetary outcomes of accepted domains are
    // immutable. Chronological priority is fixed before any new outcomes.
    public static object ResumeRemainingPopulation(Ucp1Frame[] frames,long start,long end,
        IReadOnlyDictionary<string,NativeObservedContractTerms> contracts,JsonElement previous,
        int concurrentLimit,int branchBudgetPerScenario)
    {
        if(concurrentLimit<2||branchBudgetPerScenario<concurrentLimit||!CompleteClock(frames,start,end)||
            previous.GetProperty("Study").GetString()!="OWNER_COMMON_BOOK_REMAINING_POPULATION_1"||
            previous.GetProperty("SourceStart").GetInt64()!=start||previous.GetProperty("SourceEnd").GetInt64()!=end)
            throw new ArgumentException("REMAINING_RESUME_SOURCE_SCOPE");
        var byClock=frames.Select((f,i)=>(f.At,i)).ToDictionary(x=>x.At,x=>x.i);
        object Scenario(string name,string cost)
        {
            var old=previous.GetProperty(name);
            if(old.GetProperty("CostScenario").GetString()!=cost||
                old.GetProperty("MaximumAlternativesOperationalLimit").GetInt32()!=64||
                old.GetProperty("CapitalResets").GetInt32()!=0||old.GetProperty("InitialCommonCapitalEur").GetDecimal()!=300m)
                throw new InvalidDataException("REMAINING_RESUME_ORIGINAL_SCENARIO");
            var seeds=old.GetProperty("SeedCheckpointsByIdentity");
            var observations=old.GetProperty("Observations").EnumerateArray().ToArray();
            if(observations.Length!=old.GetProperty("HeldOfferAppearances").GetInt32())
                throw new InvalidDataException("REMAINING_RESUME_ORIGINAL_ROSTER");
            var refused=observations.Where(x=>x.GetProperty("Status").GetString()=="EXPLICIT_RESOURCE_LIMIT_FULL_VOLUME_DOMAIN_NOT_RUN")
                .Select(x=>(Original:x,Offer:x.GetProperty("Offer").Deserialize<NativeFundedActionOffer>()??throw new InvalidDataException("REMAINING_RESUME_OFFER")))
                .OrderBy(x=>x.Offer.At).ThenBy(x=>x.Offer.Key,StringComparer.Ordinal).ToArray();
            if(refused.Select(x=>(x.Offer.At,x.Offer.Key)).Distinct().Count()!=refused.Length)
                throw new InvalidDataException("REMAINING_RESUME_DUPLICATE_OFFER");
            int remaining=branchBudgetPerScenario;var output=new List<object>();var counts=new Dictionary<string,int>(StringComparer.Ordinal);
            decimal domain=0m;int evaluated=0,settled=0;long settledBranches=0;
            foreach(var x in refused)
            {
                var oldRow=x.Original;var offer=x.Offer;
                string seedId=oldRow.GetProperty("InitialBookIdentity").GetString()!;
                decimal size=oldRow.GetProperty("ContractAlternatives").GetDecimal();
                if(size<=64m||size!=decimal.Truncate(size)||oldRow.GetProperty("DecisionAt").GetInt64()!=offer.At||
                    oldRow.GetProperty("Branches").GetArrayLength()!=0||!byClock.TryGetValue(offer.At,out int first)||
                    !seeds.TryGetProperty(seedId,out var seed)||seed.GetString() is not string checkpoint||
                    NativeActionTargets.Hash(checkpoint)!=seedId)
                    throw new InvalidDataException("REMAINING_RESUME_ORIGINAL_REFUSAL_IDENTITY");
                domain+=size;string status;RemainingBatch? batch=null;long elapsed=0;
                if(size>remaining)status="NOT_RUN_EXPLICIT_SCENARIO_BRANCH_BUDGET";
                else
                {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    batch=PairedRemaining(checkpoint,offer,frames,first,contracts,end,concurrentLimit,remaining);
                    elapsed=clock.ElapsedMilliseconds;
                    if(batch.InitialBookIdentity!=seedId||batch.ContractAlternatives!=size||batch.DecisionAt!=offer.At)
                        throw new InvalidDataException("REMAINING_RESUME_CONTRACT_DOMAIN_CHANGED");
                    remaining-=checked((int)size);evaluated++;status=batch.Status;
                    if(status=="SETTLED_MATCHED_COMMON_BOOK")
                    {settled++;settledBranches+=batch.Branches.Length;}
                }
                counts[status]=counts.GetValueOrDefault(status)+1;
                decimal? close=batch?.Branches.SingleOrDefault(b=>b.ResidualUnits==0m)?.FinalCashEur;
                decimal? hold=batch?.Branches.OrderByDescending(b=>b.ResidualUnits).FirstOrDefault()?.FinalCashEur;
                decimal? best=batch is {Branches.Length:>0}?batch.Branches.Max(b=>b.FinalCashEur):null;
                output.Add(new{Offer=offer,InitialBookIdentity=seedId,OriginalStatus=oldRow.GetProperty("Status").GetString(),
                    ContractAlternatives=size,Status=status,ElapsedMilliseconds=elapsed,AvailableAt=batch?.AvailableAt,
                    Branches=batch?.Branches??Array.Empty<RemainingBranch>(),CloseCash=close,HoldCash=hold,
                    HindsightBestCash=best,HindsightBestMinusClose=best-close,HindsightBestMinusHold=best-hold,
                    HindsightOnlyNotDecisionOrPortfolioProfit=true});
            }
            return new{CostScenario=cost,OriginalHeldOffers=observations.Length,OriginalResourceRefusals=refused.Length,
                RefusedDomainBranches=domain,NewEvaluatedOffers=evaluated,NewSettledBatches=settled,NewSettledBranches=settledBranches,
                BranchBudget=branchBudgetPerScenario,BranchBudgetConsumed=branchBudgetPerScenario-remaining,ConcurrentLimit=concurrentLimit,
                StatusCounts=counts,Observations=output,OriginalAcceptedOffersReevaluated=0,
                OriginalObservationBookReplayed=false,CurrentDecisionAuthorityTransferQualified=false};
        }
        return new{Study="OWNER_COMMON_BOOK_REMAINING_RESOURCE_CONTINUATION_1",SourceStart=start,SourceEnd=end,
            Central=Scenario("Central","CENTRAL"),Adverse=Scenario("Adverse","ADVERSE"),
            NewContinuousObservationBooksExecuted=0,OriginalPoliciesReplayed=0,Orders=0,BrokerRequests=0,CloudActivated=false,
            ContinuousDrawdownCertified=false,IndependentConfirmation=false};
    }

    internal sealed record Label(NativeFundedActionOffer Offer, long SettledAt, decimal DeltaEur)
    {
        public NativeCompleteSample Sample => new(Offer.Symbol, Offer.At, SettledAt, Offer.Features, DeltaEur / Offer.ScaleEur);
    }
    internal sealed record LabelWindow(long From, long Until, long? MaturityUntil = null);
    internal sealed record LabelPhase(LabelWindow Window, List<Label> Labels, Dictionary<string, int> Counts);
    internal sealed record ResearchCohort(long From, long Until, LedgerSummary Book);
    internal sealed record LabelObservation(LabelPhase[] Phases, LedgerSummary PilotBook,
        ResearchCohort[]? IndependentCohorts = null);
    internal sealed record EvaluationFold(long FitEnd, long CalibrationStart, long From, long Until);

    static NativeUnifiedPortfolioEngine Pilot(string suffix, bool generalized = false)
        => new(NativeStructuralOpportunity.Prefix +
            (generalized ? NativeFundedActionValue.GeneralFirst : NativeFundedActionValue.First) + suffix);

    static Ucp1FrameResult Observe(NativeUnifiedPortfolioEngine engine, Ucp1Frame frame, NativeFundedActionProbe probe)
        => engine.Advance(frame, NativeStructuralOpportunity.Describe, NativeImpulseExhaustionResearch.Describe, probe);

    // Authentic source adapter calls this distinct research path. The observation
    // pilot stays one continuous book; each alternative inherits its exact book.
    // Branch outcomes are labels, never summed into the pilot's portfolio PNL.
    public static object RunRemainingPopulation(Ucp1Frame[] frames,long start,long end,
        IReadOnlyDictionary<string,NativeObservedContractTerms> contracts,int maximumAlternatives=64,int? maximumTotalAlternatives=null)
    {
        if(maximumAlternatives<2||(maximumTotalAlternatives??maximumAlternatives)<maximumAlternatives||!CompleteClock(frames,start,end))
            throw new ArgumentException("REMAINING_POPULATION_SOURCE_OR_RESOURCE_DOMAIN");
        object Scenario(string suffix)
        {
            var engine=Pilot(suffix,generalized:true);
            var observations=new List<object>();var counts=new Dictionary<string,int>(StringComparer.Ordinal);
            var seeds=new Dictionary<string,string>(StringComparer.Ordinal);
            var population=new List<(NativeFundedActionOffer Offer,RemainingBatch Batch)>();
            int observationClocks=0,heldOfferAppearances=0;long completeAlternatives=0;
            for(int i=0;i<frames.Length;i++)
            {
                var frame=frames[i];
                if(frame.At%Hour!=NativeIntegratedEconomicPolicy.ClockOffsetMs||
                    !frame.Markets.Any(NativeStructuralOpportunity.ContextReady))
                {engine.Advance(frame);continue;}
                observationClocks++;
                string checkpoint=engine.ActionForkCheckpoint();
                var before=engine.ModelSummary;var probe=new NativeFundedActionProbe();
                Observe(engine,frame,probe);
                // Every held offer, not just the first action or profitable leg.
                foreach(var offer in probe.Available.Where(x=>x.Kind==NativeFundedActionValue.Close)
                    .OrderBy(x=>x.Key,StringComparer.Ordinal))
                {
                    heldOfferAppearances++;
                    var batch=PairedRemaining(checkpoint,offer,frames,i,contracts,end,maximumAlternatives,maximumTotalAlternatives);
                    if(!seeds.TryAdd(batch.InitialBookIdentity,checkpoint)&&seeds[batch.InitialBookIdentity]!=checkpoint)
                        throw new InvalidOperationException("REMAINING_POPULATION_SEED_IDENTITY_CONFLICT");
                    counts[batch.Status]=counts.GetValueOrDefault(batch.Status)+1;
                    if(batch.Status=="SETTLED_MATCHED_COMMON_BOOK")completeAlternatives+=batch.Branches.Length;
                    population.Add((offer,batch));
                    decimal? closeCash=batch.Branches.SingleOrDefault(x=>x.ResidualUnits==0m)?.FinalCashEur;
                    observations.Add(new{Offer=offer,batch.InitialBookIdentity,batch.DecisionAt,batch.AvailableAt,
                        batch.Status,batch.ContractAlternatives,InitialCashEur=before.CashEur,
                        HeldBefore=before.OpenPositions,PendingBefore=before.PendingIntents,
                        Branches=batch.Branches.Select(x=>new{x.ResidualUnits,x.FinalCashEur,x.ManagedNetEur,
                            x.OtherPortfolioNetEur,CommonBookDeltaVersusClose=closeCash is decimal c?x.FinalCashEur-c:(decimal?)null,
                            x.EventChainHash,x.MaximumSampledDrawdown,x.RequestedFragmentConfirmed}).ToArray()});
                }
            }
            var book=NativeStructuralResearch.DevelopmentBook(engine,start,end,contracts,includeEquityTrace:false);
            return new{CostScenario=suffix==""?"CENTRAL":"ADVERSE",InitialCommonCapitalEur=300,
                CapitalResets=0,ContinuousObservationBook=book.Report,ObservationClocks=observationClocks,
                HeldOfferAppearances=heldOfferAppearances,StatusCounts=counts,
                SeedCheckpointsByIdentity=seeds,ConservedSeedCheckpoints=seeds.Count,ResearchSeedsSealedOnly=true,
                SettledBatches=population.Count(x=>x.Batch.Status=="SETTLED_MATCHED_COMMON_BOOK"),
                SettledAlternativeBranches=completeAlternatives,Observations=observations,
                MaximumAlternativesOperationalLimit=maximumAlternatives,
                MaximumTotalAlternativesOperationalLimit=maximumTotalAlternatives??maximumAlternatives,
                RejectedAlternativesAreNotInferior=true,BranchCashIsNotAdditivePortfolioProfit=true,
                CurrentDecisionAuthorityTransferQualified=false};
        }
        return new{Study="OWNER_COMMON_BOOK_REMAINING_POPULATION_1",SourceStart=start,SourceEnd=end,
            Central=Scenario(""),Adverse=Scenario("_ADVERSE"),ExactOriginalPolicyBooksReplayed=0,
            NewContinuousObservationBooksExecuted=2,ExistingControlFamilyReused=true,
            OriginalPredictorsRefitted=0,Orders=0,BrokerRequests=0,CloudActivated=false,
            ContinuousDrawdownCertified=false,IndependentConfirmation=false};
    }

    internal static (decimal? DeltaEur, long At, string Status) Paired(string checkpoint, NativeFundedActionOffer offer,
        Ucp1Frame[] frames, int first, IReadOnlyDictionary<string, NativeObservedContractTerms> contracts,
        long untilExclusive = long.MaxValue)
    {
        long lastAt = frames[first].At;
        if (lastAt >= untilExclusive) throw new ArgumentException("FUNDED_ACTION_EMPTY_FORK_INTERVAL");
        var chosen = NativeUnifiedPortfolioEngine.Restore(checkpoint);
        var alternative = NativeUnifiedPortfolioEngine.Restore(checkpoint);
        var action = new NativeFundedActionProbe
        {
            Enter = offer.Kind == NativeFundedActionValue.Enter ? offer.Key : null,
            Close = offer.Kind == NativeFundedActionValue.Close ? offer.Key : null
        };
        var baseline = new NativeFundedActionProbe { Wait = offer.Kind == NativeFundedActionValue.Enter };
        int tripsBefore = chosen.ModelSummary.CompleteRoundTrips;
        var take = Observe(chosen, frames[first], action);
        var leave = Observe(alternative, frames[first], baseline);
        if (!action.Available.Any(x => x.Kind == offer.Kind && x.Key == offer.Key) ||
            !baseline.Available.Any(x => x.Kind == offer.Kind && x.Key == offer.Key))
            throw new InvalidOperationException("FUNDED_ACTION_FORK_PREFIX_MISMATCH");

        bool HasGap(NativeUnifiedPortfolioEngine branch, Ucp1Frame frame, Ucp1FrameResult result)
            => result.Held > 0 && result.ModelBook.LiquidationEquityEur is null ||
                branch.ActiveSymbols.Any(symbol => !frame.Markets.Any(m => m.Symbol == symbol && m.Integrated?.Path?.Complete == true));
        bool unknownPath = HasGap(chosen, frames[first], take) || HasGap(alternative, frames[first], leave);
        for (int i = first + 1; i < frames.Length && frames[i].At < untilExclusive; i++)
        {
            lastAt = frames[i].At;
            take = chosen.Advance(frames[i]);
            leave = alternative.Advance(frames[i]);
            unknownPath |= HasGap(chosen, frames[i], take) || HasGap(alternative, frames[i], leave);
            if (take.Held + take.Pending + leave.Held + leave.Pending != 0) continue;
            var trips = chosen.CompleteModelTrips.Skip(tripsBefore).Concat(alternative.CompleteModelTrips.Skip(tripsBefore)).ToArray();
            if (unknownPath || trips.Any(t => t.CrossedUnknownHistory))
                return (null, frames[i].At, "UNKNOWN_PATH_OR_MARK");
            if (trips.Any(t => NativeStructuralResearch.FinancingUnverified(t, contracts[t.Symbol])))
                return (null, frames[i].At, "UNVERIFIED_FINANCING");
            return (take.ModelBook.CashEur - leave.ModelBook.CashEur, frames[i].At, "SETTLED");
        }
        return (null, lastAt, "RIGHT_CENSORED");
    }

    internal static LabelObservation ObserveLabels(Ucp1Frame[] frames, LabelWindow[] windows, string suffix,
        IReadOnlyDictionary<string, NativeObservedContractTerms> contracts)
    {
        if (windows.Any(w => w.From >= w.Until || w.MaturityUntil < w.Until) ||
            windows.Zip(windows.Skip(1)).Any(pair => pair.First.Until > pair.Second.From))
            throw new ArgumentException("FUNDED_ACTION_LABEL_WINDOW_OVERLAP");

        var phases = windows.Select(w => new LabelPhase(w, new(), new(StringComparer.Ordinal))).ToArray();
        var engine = Pilot(suffix);
        int window = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = frames[i];
            while (window < phases.Length && frame.At >= phases[window].Window.Until) window++;
            // Only the counterfactual branches stop at a label boundary. The pilot prices and
            // manages the same positions and intents at every clock, including embargoes.
            if (window == phases.Length || frame.At < phases[window].Window.From ||
                frame.At % Hour != NativeIntegratedEconomicPolicy.ClockOffsetMs ||
                !frame.Markets.Any(NativeStructuralOpportunity.ContextReady))
            {
                engine.Advance(frame);
                continue;
            }
            var phase = phases[window];
            string checkpoint = engine.ActionForkCheckpoint();
            var probe = new NativeFundedActionProbe();
            Observe(engine, frame, probe);
            foreach (var kind in probe.Available.GroupBy(o => o.Kind))
            {
                var offer = kind.OrderBy(ProbeOrder, StringComparer.Ordinal).First();
                var (delta, settled, status) = Paired(checkpoint, offer, frames, i, contracts, phase.Window.MaturityUntil ?? phase.Window.Until);
                string key = offer.Group + "/" + status;
                phase.Counts[key] = phase.Counts.GetValueOrDefault(key) + 1;
                if (delta is decimal value) phase.Labels.Add(new(offer, settled, value));
            }
        }
        return new(phases, engine.ModelSummary);
    }

    // NEW, distinct development mode only: fixed chronological Monday-to-Monday
    // research cohorts start from separately funded EUR300 pilot experiments.
    // Their cash/PNL MUST NEVER be summed, promoted or represented as the
    // continuous EUR300 economic portfolio. Each actual tested policy remains
    // a single uninterrupted funded book in Evaluate().
    // Historical as-of quotes and the identical counterfactual fill engine
    // continue to determine every research label. An exhausted pilot in one
    // research week cannot erase the future weeks' available market actions.
    internal static LabelObservation ObserveIndependentResearchCohorts(
        Ucp1Frame[] frames, LabelWindow[] windows, string suffix,
        IReadOnlyDictionary<string, NativeObservedContractTerms> contracts,
        bool generalized = false)
    {
        if (frames.Length == 0 || windows.Length == 0 ||
            windows.Any(w => w.From >= w.Until || w.MaturityUntil < w.Until) ||
            windows.Zip(windows.Skip(1)).Any(pair => pair.First.Until > pair.Second.From))
            throw new ArgumentException("FUNDED_ACTION_COHORT_WINDOW_INVALID");

        var phases = windows.Select(w => new LabelPhase(w, new(), new(StringComparer.Ordinal))).ToArray();
        var cohorts = new List<ResearchCohort>(phases.Length);
        int next = 0;
        foreach (var phase in phases)
        {
            // Ex-ante fixed observation cohort, not a backtest reset or
            // portfolio replenishment. The cohort never carries its debt
            // or cash into the next week's research observation schedule.
            var pilot = Pilot(suffix, generalized);
            while (next < frames.Length && frames[next].At < phase.Window.From) next++;
            int i = next;
            for (; i < frames.Length && frames[i].At < phase.Window.Until; i++)
            {
                var frame = frames[i];
                if (frame.At % Hour != NativeIntegratedEconomicPolicy.ClockOffsetMs ||
                    !frame.Markets.Any(NativeStructuralOpportunity.ContextReady))
                {
                    pilot.Advance(frame);
                    continue;
                }
                string checkpoint = pilot.ActionForkCheckpoint();
                var probe = new NativeFundedActionProbe();
                Observe(pilot, frame, probe);
                // Only the new general study samples a deterministic candidate
                // per direction and action kind. Existing original/cohort paths
                // retain their exact earlier one-per-kind sampling semantics.
                var sampled = generalized
                    ? probe.Available.GroupBy(o => (o.Kind, o.Side))
                        .Select(g => g.OrderBy(ProbeOrder, StringComparer.Ordinal).First())
                    : probe.Available.GroupBy(o => o.Kind)
                        .Select(g => g.OrderBy(ProbeOrder, StringComparer.Ordinal).First());
                foreach (var offer in sampled)
                {
                    var (delta, settled, status) = Paired(checkpoint, offer, frames, i, contracts,
                        phase.Window.MaturityUntil ?? phase.Window.Until);
                    string key = offer.Group + "/" + status;
                    phase.Counts[key] = phase.Counts.GetValueOrDefault(key) + 1;
                    if (delta is decimal value) phase.Labels.Add(new(offer, settled, value));
                }
            }
            cohorts.Add(new(phase.Window.From, phase.Window.Until, pilot.ModelSummary));
            next = i;
        }
        return new(phases, cohorts[^1].Book, cohorts.ToArray());
    }

    static string ProbeOrder(NativeFundedActionOffer o)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            FormattableString.Invariant($"FUNDED_ACTION_20261120/{o.At}/{o.Group}/{o.Key}"))));

    internal static NativeFundedActionModel BuildModel(IEnumerable<(string Key, NativeCompleteSample[] Training,
        NativeCompleteSample[] Calibration)> data, long fitEnd, long calibrationEnd, bool adverse)
    {
        var result = new Dictionary<string, NativeFundedActionDistributions>(StringComparer.Ordinal);
        foreach (var (key, training, calibration) in data)
        {
            if (training.Any(x => x.SettledAt >= fitEnd || x.SettledAt <= x.DecisionAt) ||
                calibration.Any(x => x.DecisionAt < fitEnd || x.SettledAt >= calibrationEnd || x.SettledAt <= x.DecisionAt))
                throw new ArgumentException("FUNDED_ACTION_FIT_FOLD_OVERLAP");
            var pooled = training.Select(x => x with { Features = new[] { 0m } }).ToArray();
            // Break the feature/outcome link within each training week. No holdout row is transformed or fitted.
            var placebo = training.GroupBy(x => x.DecisionAt / Week).SelectMany(g =>
            {
                var rows = g.OrderBy(x => x.DecisionAt).ThenBy(x => x.Symbol, StringComparer.Ordinal).ToArray();
                return rows.Length < 2 ? Array.Empty<NativeCompleteSample>() :
                    rows.Select((x, i) => x with { Features = rows[(i + rows.Length / 2) % rows.Length].Features });
            }).ToArray();
            result.Add(key, new(Calibrate(training, calibration, false), Calibrate(pooled, calibration, true),
                Calibrate(placebo, calibration, false)));
        }
        var model = new NativeFundedActionModel(fitEnd, calibrationEnd, adverse, result);
        model.Validate();
        return model;
    }

    static NativeCompleteDistribution? Calibrate(NativeCompleteSample[] fit, NativeCompleteSample[] calibration, bool pooled)
    {
        var model = new NativeCompleteDistribution(fit, false);
        var days = calibration.Select(x => (x, Forecast: model.Predict(pooled ? new[] { 0m } : x.Features, x.DecisionAt, 1m)))
            .Where(x => x.Forecast is not null).GroupBy(x => x.x.DecisionAt / Day)
            .Select(g => g.Average(x => x.x.OutcomeR - x.Forecast!.Mean)).OrderBy(x => x).ToArray();
        if (days.Length < 4) return null;
        decimal bias = days.Average();
        decimal residualP10 = days[(int)Math.Floor((days.Length - 1) * .10m)];
        return model with { BiasR = bias, UncertaintyR = Math.Max(0m, bias - residualP10) };
    }

    sealed record ScoredLabel(Label Label, NativeFundedActionModel Model);

    static object Metrics(ScoredLabel[] rows, string variant)
    {
        var scored = rows.Select(x => (x.Label, Prediction: x.Model.Predict(variant, x.Label.Offer)))
            .Where(x => x.Prediction is not null).Select(x => (x.Label, P: x.Prediction!)).ToArray();
        if (scored.Length == 0) return new { Eligible = rows.Length, Scored = 0 };
        return new
        {
            Eligible = rows.Length, Scored = scored.Length,
            MeanPredictionEur = scored.Average(x => x.P.Mean), MeanSettledDeltaEur = scored.Average(x => x.Label.DeltaEur),
            MeanAbsoluteErrorEur = scored.Average(x => Math.Abs(x.P.Mean - x.Label.DeltaEur)),
            Brier = scored.Average(x =>
            {
                decimal residual = x.P.PositiveProbability - (x.Label.DeltaEur > 0m ? 1m : 0m);
                return residual * residual;
            }),
            P10P90Coverage = (decimal)scored.Count(x => x.P.P10 <= x.Label.DeltaEur && x.P.P90 >= x.Label.DeltaEur) / scored.Length,
            ProbabilityBins = scored.GroupBy(x => Math.Min(4, (int)(5 * x.P.PositiveProbability))).ToDictionary(g => g.Key,
                g => new { N = g.Count(), Forecast = g.Average(x => x.P.PositiveProbability),
                    Observed = (decimal)g.Count(x => x.Label.DeltaEur > 0m) / g.Count() })
        };
    }

    static decimal?[] WeeklyNet(NativeUnifiedPortfolioEngine engine, long start, long end,
        IReadOnlyDictionary<string, NativeObservedContractTerms> contracts)
    {
        var closes = engine.CommonBookEquityPath.GroupBy(x => (x.At - start) / Week)
            .ToDictionary(g => g.Key, g => g.Last());
        var unsupported = engine.CompleteModelTrips
            .Where(t => t.CrossedUnknownHistory || NativeStructuralResearch.FinancingUnverified(t, contracts[t.Symbol]))
            .Select(t => (t.CloseAt - start) / Week).ToHashSet();
        var result = new decimal?[(end - start) / Week];
        Ucp1CurvePoint? previous = null;
        for (int i = 0; i < result.Length; i++)
        {
            var close = closes[i];
            if ((previous is null or { Held: 0, Pending: 0 }) && close is { Held: 0, Pending: 0 } && !unsupported.Contains(i))
                result[i] = close.CashEur - (previous?.CashEur ?? OwnerRiskAuthority.InitialCapitalEur);
            previous = close;
        }
        return result;
    }

    static decimal? SignFlipProbability(decimal?[] deltas)
    {
        if (deltas.Any(x => x is null)) return null;
        var values = deltas.Select(x => x!.Value).ToArray();
        decimal observed = values.Sum();
        int patterns = 1 << values.Length, asHigh = 0;
        for (int mask = 0; mask < patterns; mask++)
            if (values.Select((x, i) => (mask & (1 << i)) == 0 ? x : -x).Sum() >= observed) asHigh++;
        return (decimal)asHigh / patterns;
    }

    static bool CompleteClock(Ucp1Frame[] frames, long start, long end)
        => frames.Length > 0 && frames[0].At == start + NativeIntegratedEconomicPolicy.ClockOffsetMs &&
            frames[^1].At == end - NativeIntegratedLifecycle.IntervalMs + NativeIntegratedEconomicPolicy.ClockOffsetMs &&
            !frames.Zip(frames.Skip(1)).Any(pair => pair.Second.At - pair.First.At != NativeIntegratedLifecycle.IntervalMs);

    public static object Run(Ucp1Frame[] frames, IReadOnlyDictionary<string, NativeObservedContractTerms> contracts)
    {
        if (!CompleteClock(frames, Start, End)) throw new ArgumentException("FUNDED_ACTION_PROSPECTIVE_CALENDAR");
        var windows = new LabelWindow[] { new(Start, FitEnd), new(CalibrationStart, CalibrationEnd), new(EvaluationStart, End) };
        return Evaluate(frames, windows, new[] { new EvaluationFold(FitEnd, CalibrationStart, EvaluationStart, End) },
            contracts, prospective: true);
    }

    internal static (LabelWindow[] Windows, EvaluationFold[] Folds) HistoricalSchedule(long start, long end)
    {
        // Unix epoch was Thursday; Monday after epoch is day four.
        long firstMonday = EpochMonday + (start - EpochMonday + Week - 1) / Week * Week;
        long fullWeeks = (end - firstMonday) / Week;
        if (fullWeeks < 3) throw new ArgumentException("FUNDED_ACTION_HISTORICAL_FIT_CALIBRATION_TEST_WEEKS");
        var windows = Enumerable.Range(0, (int)fullWeeks)
            .Select(i => new LabelWindow(firstMonday + i * Week, firstMonday + (i + 1) * Week, end)).ToArray();
        var folds = windows.Skip(2).Select(w => new EvaluationFold(w.From - Week, w.From - Week, w.From, w.Until)).ToArray();
        return (windows, folds);
    }

    // The previously executed RunHistorical remains frozen. This separately
    // named development path changes the research sampling experiment only.
    public static object RunHistoricalIndependentCohorts(Ucp1Frame[] frames, long start, long end,
        IReadOnlyDictionary<string, NativeObservedContractTerms> contracts)
    {
        if (start < Week || start % Day != 0 || end % Day != 0 || !CompleteClock(frames, start, end))
            throw new ArgumentException("FUNDED_ACTION_HISTORICAL_COHORT_CALENDAR");
        var (windows, folds) = HistoricalSchedule(start, end);
        return Evaluate(frames, windows, folds, contracts, prospective: false, independentCohorts: true);
    }

    // Newly registered, non-structural, bidirectional hypothesis. The original
    // RunHistorical and the post-#421 cohort run are not modified or rerun.
    public static object RunHistoricalGeneral(Ucp1Frame[] frames, long start, long end,
        IReadOnlyDictionary<string, NativeObservedContractTerms> contracts)
    {
        if (start < Week || start % Day != 0 || end % Day != 0 || !CompleteClock(frames, start, end))
            throw new ArgumentException("FUNDED_GENERAL_HISTORICAL_CALENDAR");
        var (windows, folds) = HistoricalSchedule(start, end);
        return Evaluate(frames, windows, folds, contracts, prospective: false,
            independentCohorts: true, generalized: true);
    }

    public static object RunHistorical(Ucp1Frame[] frames, long start, long end,
        IReadOnlyDictionary<string, NativeObservedContractTerms> contracts)
    {
        if (start < Week || start % Day != 0 || end % Day != 0 || !CompleteClock(frames, start, end))
            throw new ArgumentException("FUNDED_ACTION_HISTORICAL_CALENDAR");
        var (windows, folds) = HistoricalSchedule(start, end);
        return Evaluate(frames, windows, folds, contracts, prospective: false);
    }

    static object Evaluate(Ucp1Frame[] frames, LabelWindow[] windows, EvaluationFold[] folds,
        IReadOnlyDictionary<string, NativeObservedContractTerms> contracts, bool prospective,
        bool independentCohorts = false, bool generalized = false)
    {
        if (generalized && !independentCohorts)
            throw new ArgumentException("FUNDED_GENERAL_REQUIRES_RESEARCH_COHORTS");
        long evaluationStart = folds[0].From, evaluationEnd = folds[^1].Until;
        var cases = frames.Where(f => f.At >= evaluationStart && f.At < evaluationEnd).ToArray();
        var weeks = cases.GroupBy(f => (f.At - evaluationStart) / Week).Select(g => new
        {
            WeekStart = evaluationStart + g.Key * Week,
            Clocks = g.Count(),
            ObservedClocks = g.Count(f => f.Markets.Length > 0),
            Symbols = g.SelectMany(f => f.Markets).GroupBy(m => m.Symbol).ToDictionary(m => m.Key,
                m => new { Quotes = m.Count(), ReadyContext = m.Count(NativeStructuralOpportunity.ContextReady),
                    CompletePaths = m.Count(x => x.Integrated?.Path?.Complete == true) })
        }).ToArray();

        object Scenario(string suffix)
        {
            var observed = independentCohorts
                ? ObserveIndependentResearchCohorts(frames, windows, suffix, contracts, generalized)
                : ObserveLabels(frames, windows, suffix, contracts);
            var labels = observed.Phases.SelectMany(p => p.Labels).ToArray();
            var models = folds.Select(fold =>
            {
                var fit = labels.Where(x => x.SettledAt < fold.FitEnd);
                var calibration = labels.Where(x => x.Offer.At >= fold.CalibrationStart && x.SettledAt < fold.From)
                    .ToLookup(x => x.Offer.Group, StringComparer.Ordinal);
                long availableAt = prospective ? CalibrationEnd : fold.From;
                var model = BuildModel(fit.GroupBy(x => x.Offer.Group).Select(g => (g.Key, g.Select(x => x.Sample).ToArray(),
                    calibration[g.Key].Select(x => x.Sample).ToArray())), fold.FitEnd, availableAt, suffix == "_ADVERSE");
                return model with { SourceSymbols = contracts.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray() };
            }).ToArray();
            var test = folds.SelectMany((fold, i) => labels.Where(x => x.Offer.At >= fold.From && x.Offer.At < fold.Until)
                .Select(x => new ScoredLabel(x, models[i]))).ToArray();
            var books = new Dictionary<string, object>(StringComparer.Ordinal);
            var net = new Dictionary<string, decimal?>(StringComparer.Ordinal);
            var weekly = new Dictionary<string, decimal?[]>(StringComparer.Ordinal);
            foreach (string variant in generalized ? NativeFundedActionValue.GeneralVariants :
                NativeFundedActionValue.Variants)
            {
                var engine = new NativeUnifiedPortfolioEngine(NativeStructuralOpportunity.Prefix + variant + suffix);
                int next = 0;
                foreach (var frame in cases)
                {
                    if (next < folds.Length && frame.At >= folds[next].From)
                    {
                        engine.UseFundedActionModel(models[next], frame.At);
                        next++;
                    }
                    engine.Advance(frame);
                }
                var report = NativeStructuralResearch.DevelopmentBook(engine, evaluationStart, evaluationEnd, contracts,
                    includeEquityTrace: prospective);
                var completeTrips = engine.CompleteModelTrips;
                var bySymbol = completeTrips.GroupBy(t => t.Symbol).ToDictionary(g => g.Key,
                    g => new { Trades = g.Count(), NetEur = g.Sum(t => t.NetEur) });
                books.Add(variant, new { Book = report.Report, ActionValues = engine.FundedActionReceipts, BySymbol = bySymbol });
                net.Add(variant, report.CompleteModeledNet);
                weekly.Add(variant, WeeklyNet(engine, evaluationStart, evaluationEnd, contracts));
            }

            var variants = generalized
                ? new[] { NativeFundedActionValue.GeneralContext, NativeFundedActionValue.GeneralPooled,
                    NativeFundedActionValue.GeneralPlacebo }
                : new[] { NativeFundedActionValue.Context, NativeFundedActionValue.Pooled, NativeFundedActionValue.Placebo };
            string context = generalized ? NativeFundedActionValue.GeneralContext : NativeFundedActionValue.Context;
            string cash = generalized ? NativeFundedActionValue.GeneralCash : NativeFundedActionValue.Cash;
            string first = generalized ? NativeFundedActionValue.GeneralFirst : NativeFundedActionValue.First;
            object Forecasts(ScoredLabel[] rows) => variants.ToDictionary(v => v, v => Metrics(rows, v));
            var common = test.Where(x => variants.All(v => x.Model.Predict(v, x.Label.Offer) is not null)).ToArray();
            var primary = new[] { cash, first }.Select(v =>
            {
                var deltas = weekly[context].Zip(weekly[v], (contextNet, control) => contextNet - control).ToArray();
                return (Control: v, Deltas: deltas, P: prospective ? SignFlipProbability(deltas) : null);
            }).OrderBy(x => x.P ?? decimal.MaxValue).ToArray();
            var holm = primary.All(x => x.P.HasValue) ? primary.Select((x, i) => new
            {
                x.Control, WeeklyDeltasEur = x.Deltas, OneSidedP = x.P,
                HolmRejectedAtFivePercent = primary.Take(i + 1).Select((t, rank) => t.P <= .05m / (2 - rank)).All(x => x)
            }).ToArray() : null;
            return new
            {
                // In the new mode there is deliberately NO single continuous
                // research pilot. Only evaluated policies have continuous books.
                Pilot = independentCohorts ? (object?)null : observed.PilotBook,
                ResearchSampling = generalized
                    ? "GENERAL_BIDIRECTIONAL_DETERMINISTIC_DIRECTION_SAMPLING_IN_INDEPENDENT_LABEL_COHORTS_NOT_PNL"
                    : independentCohorts ? "FIXED_WEEKLY_INDEPENDENT_EUR300_LABEL_EXPERIMENTS_NOT_PORTFOLIO_PNL"
                    : "CONTINUOUS_FIRST_PILOT",
                IndependentResearchCohorts = observed.IndependentCohorts,
                LabelCoverage = observed.Phases.Select(p => new { p.Window, p.Counts }),
                Training = prospective ? observed.Phases[0].Counts : null,
                Calibration = prospective ? observed.Phases[1].Counts : null,
                TestLabels = prospective ? observed.Phases[2].Counts : null,
                Model = prospective ? models[0] : null,
                ModelCohorts = folds.Select((f, i) => new { Fold = f, models[i].AvailableAt,
                    Groups = models[i].Actions.ToDictionary(x => x.Key, x => x.Value.Context?.Samples.Length) }),
                CalibrationMetrics = Forecasts(test),
                MatchedForecastRows = Forecasts(common),
                ByMechanism = test.GroupBy(x => x.Label.Offer.Group).ToDictionary(g => g.Key, g => Forecasts(g.ToArray())),
                ByRegime = test.GroupBy(x => x.Label.Offer.Features[1] * x.Label.Offer.Features[3] > 0m
                    ? "M15_H1_ALIGNED" : "M15_H1_OTHER").ToDictionary(g => g.Key, g => Forecasts(g.ToArray())),
                Books = books, CompleteModeledNetEur = net, CompleteComparableWeeklyNetEur = weekly,
                PrimaryAdverseComparisons = suffix == "_ADVERSE" ? holm : null,
                ContextMinusControlsEur = net.Where(x => x.Key != context)
                    .ToDictionary(x => x.Key, x => net[context] - x.Value)
            };
        }

        return new
        {
            Evidence = generalized ? "GENERAL_STATE_HISTORICAL_DEVELOPMENT_EXPOSED" :
                prospective ? "PROSPECTIVE_RESEARCH" : "HISTORICAL_DEVELOPMENT",
            SourceStart = frames[0].At - NativeIntegratedEconomicPolicy.ClockOffsetMs,
            SourceEnd = frames[^1].At + NativeIntegratedLifecycle.IntervalMs - NativeIntegratedEconomicPolicy.ClockOffsetMs,
            EvaluationStart = evaluationStart, End = evaluationEnd,
            FitEnd = prospective ? FitEnd : (long?)null,
            CalibrationStart = prospective ? CalibrationStart : (long?)null,
            CalibrationEnd = prospective ? CalibrationEnd : (long?)null,
            Symbols = contracts.Keys.OrderBy(x => x, StringComparer.Ordinal), EvaluationCoverage = weeks,
            Central = Scenario(""), Adverse = Scenario("_ADVERSE"), ResearchOnly = true,
            IndependentConfirmation = false, Orders = 0, CloudActivation = false
        };
    }
}
