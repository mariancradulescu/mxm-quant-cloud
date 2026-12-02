using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record ObserverEpisodeKey(string Symbol,string Family,int Side);
    sealed record ObserverEpisode(ObserverEpisodeKey Key,NativeUnifiedPortfolioEngine Book);
    sealed record ObserverEpisodeCheckpoint(ObserverEpisodeKey Key,string Book);
    sealed record ObserverCheckpoint(long ObservedThrough,int MaxConcurrent,int MaxConcurrentEpisodes,
        Dictionary<string,int> Counts,NativeEurCalibrationOutcome[] Labels,
        ObserverEpisodeCheckpoint?[] Episodes,int[] FreeSlots);

    sealed record CompactObserverHeader(string Format,long ObservedThrough,int MaxConcurrent,int MaxConcurrentEpisodes,
        Dictionary<string,int> Counts,NativeEurCalibrationOutcome[] Labels,int EpisodeCount,int[] FreeSlots);

    sealed class EurOpportunityObserver(NativeEurDevelopmentProfile profile,string scenario,decimal stress,
        EerEvidence source,EerProtectionTape protection,Dictionary<string,EerStream> markets)
    {
        readonly NativeEurDevelopmentProfile episodeProfile=profile with
            {CaptureStudyDiagnostics=false,LearnFromOpportunityEpisodes=false,ObserveFamilyDirectionsOnClosedBars=false,UseRotatingOpportunityObservationClock=false,UseMechanismOpportunityObservationClock=false};
        readonly Dictionary<ObserverEpisodeKey,int> active=new();
        readonly List<ObserverEpisode?> episodes=new();
        readonly Stack<int> freeSlots=new();
        NativeUnifiedPortfolioEngine? descriptor;
        readonly List<NativeEurCalibrationOutcome> labels=new();
        readonly Dictionary<string,int> results=new(StringComparer.Ordinal);
        long observedThrough;
        int maxConcurrent;
        int maxConcurrentEpisodes;

        static bool CompactObserver=>Environment.GetEnvironmentVariable("MXM_ECONOMIC_COMPACT_OBSERVER")=="1";
        NativeUnifiedPortfolioEngine ResearchEpisode()
        {
            var book=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe,
                fundingScenarioId:scenario,eurDevelopmentProfile:episodeProfile);
            if(CompactObserver)book.EnableCompactObserverTrace();
            return book;
        }

        void Count(string reason,int amount=1) => results[reason]=results.GetValueOrDefault(reason)+amount;

        public ObserverCheckpoint Checkpoint()=>new(observedThrough,maxConcurrent,maxConcurrentEpisodes,
            results,labels.ToArray(),episodes.Select(episode=>episode is null?null:
                new ObserverEpisodeCheckpoint(episode.Key,episode.Book.HistoricalEurCheckpoint())).ToArray(),
            freeSlots.ToArray());

        public void WriteCheckpoint(string path)
        {
            string temporary=path+".tmp";
            using(var file=new FileStream(temporary,FileMode.Create,FileAccess.Write))
            {
                if(CompactObserver)
                {
                    using var zip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionLevel.Fastest,true);
                    var header=new CompactObserverHeader("MXM_OBSERVER_CHUNKED_V1",observedThrough,maxConcurrent,maxConcurrentEpisodes,
                        results,labels.ToArray(),episodes.Count,freeSlots.ToArray());
                    NativeHistoricalCheckpointJson.WriteJsonLine(zip,header);
                    foreach(var episode in episodes)
                    {
                        var item=episode is null?null:new ObserverEpisodeCheckpoint(episode.Key,episode.Book.HistoricalEurCheckpoint());
                        NativeHistoricalCheckpointJson.WriteJsonLine(zip,item);
                    }
                }
                else NativeHistoricalCheckpointJson.WriteObserver(file,observedThrough,maxConcurrent,maxConcurrentEpisodes,
                    results,labels,episodes.Select(episode=>episode is null?null:
                        new ObserverEpisodeCheckpoint(episode.Key,episode.Book.HistoricalEurCheckpoint())),freeSlots);
                file.Flush(true);
            }
            File.Move(temporary,path,true);
        }

        public void RestoreFile(string path,long expectedClock)
        {
            using var file=File.OpenRead(path);
            int first=file.ReadByte(),second=file.ReadByte();file.Position=0;
            if(first==31&&second==139)
            {
                using var zip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionMode.Decompress);
                using var input=new StreamReader(zip);
                var header=JsonSerializer.Deserialize<CompactObserverHeader>(input.ReadLine()??throw new InvalidDataException("EUR_OBSERVER_HEADER"),
                    NativeHistoricalCheckpointJson.Options)??throw new InvalidDataException("EUR_OBSERVER_HEADER");
                if(header.Format!="MXM_OBSERVER_CHUNKED_V1")throw new InvalidDataException("EUR_OBSERVER_FORMAT");
                IEnumerable<ObserverEpisodeCheckpoint?> Entries()
                {
                    for(int i=0;i<header.EpisodeCount;i++)
                    {
                        string line=input.ReadLine()??throw new InvalidDataException("EUR_OBSERVER_TRUNCATED");
                        yield return JsonSerializer.Deserialize<ObserverEpisodeCheckpoint>(line,NativeHistoricalCheckpointJson.Options);
                    }
                    if(input.ReadLine() is not null)throw new InvalidDataException("EUR_OBSERVER_TRAILING_ROWS");
                }
                RestoreEntries(header.ObservedThrough,header.MaxConcurrent,header.MaxConcurrentEpisodes,
                    header.Counts,header.Labels,header.FreeSlots,header.EpisodeCount,Entries(),expectedClock);
            }
            else
            {
                var state=JsonSerializer.Deserialize<ObserverCheckpoint>(file,NativeHistoricalCheckpointJson.Options)
                    ??throw new InvalidDataException("FACTORIAL_CHECKPOINT_OBSERVER");
                Restore(state,expectedClock);
            }
        }
        public void Restore(ObserverCheckpoint state,long expectedClock)
            =>RestoreEntries(state.ObservedThrough,state.MaxConcurrent,state.MaxConcurrentEpisodes,state.Counts,
                state.Labels,state.FreeSlots,state.Episodes.Length,state.Episodes,expectedClock);

        void RestoreEntries(long through,int concurrent,int concurrentEpisodes,Dictionary<string,int> counts,
            NativeEurCalibrationOutcome[] matured,int[] slots,int count,IEnumerable<ObserverEpisodeCheckpoint?> savedEpisodes,long expectedClock)
        {
            if(through!=expectedClock||matured.Any(x=>x.AvailableAt>expectedClock)||count<0||
                slots.Distinct().Count()!=slots.Length||slots.Any(i=>i<0||i>=count))
                throw new ArgumentException("EUR_OBSERVER_CHECKPOINT_CLOCK_OR_SLOTS");
            var free=slots.ToHashSet();
            observedThrough=through;maxConcurrent=concurrent;maxConcurrentEpisodes=concurrentEpisodes;
            foreach(var (reason,value) in counts)results.Add(reason,value);
            labels.AddRange(matured);
            int index=0;
            foreach(var saved in savedEpisodes)
            {
                if(index>=count||free.Contains(index)!=(saved is null))
                    throw new ArgumentException("EUR_OBSERVER_CHECKPOINT_SLOT_PARITY");
                if(saved is null)episodes.Add(null);
                else
                {
                    var episode=NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(saved.Book);
                    if(episode.FundingScenarioId!=scenario||episode.PolicyName!=NativeUnifiedPortfolioEngine.EurGeneralProbe||
                        episode.LastObservationAt!=expectedClock||!markets.ContainsKey(saved.Key.Symbol))
                        throw new ArgumentException("EUR_OBSERVER_CHECKPOINT_EPISODE");
                    if(CompactObserver)episode.EnableCompactObserverTrace();
                    active.Add(saved.Key,index);episodes.Add(new(saved.Key,episode));
                }
                index++;
            }
            if(index!=count)throw new ArgumentException("EUR_OBSERVER_CHECKPOINT_COUNT");
            foreach(int slot in slots.Reverse())freeSlots.Push(slot);
        }

        void Admit(ObserverEpisodeKey key,NativeUnifiedPortfolioEngine book)
        {
            var episode=new ObserverEpisode(key,book);
            if(freeSlots.TryPop(out int slot))episodes[slot]=episode;
            else {slot=episodes.Count;episodes.Add(episode);}
            active.Add(key,slot);
        }

        public void Advance(Ucp1Frame frame)
        {
            observedThrough=frame.At;
            using (NativeEconomicProfiler.Measure("observer.active_episodes"))
            for(int slot=0;slot<episodes.Count;slot++)
            {
                if(episodes[slot] is not { } current)continue;
                var episode=current.Book;
                using (NativeEconomicProfiler.Measure("observer.tick_protection"))
                    protection.Between(episode,frame.At-1,source,markets,scenario,stress);
                using (NativeEconomicProfiler.Measure("observer.episode_advance"))
                    source.Advance(episode,frame with {ObservationEpisodeOnly=true,
                        Protection=protection.GridCoverage(episode,frame.At)},markets,scenario,stress);
                var book=episode.ModelSummary;
                if(book.OpenPositions+book.PendingIntents>0)continue;
                active.Remove(current.Key);
                episodes[slot]=null;
                freeSlots.Push(slot);
                if(episode.CompleteModelTrips.SingleOrDefault() is not { } trip)
                {Count("ENTRY_EXPIRED_OR_FAILED_REVALIDATION");continue;}
                Count("CLOSED");
                if(episode.ExportEurCalibration().Outcomes.SingleOrDefault() is { } label)
                {
                    // The common book ID is symbol/family/clock; independent
                    // counterfactual LONG and SHORT labels also need direction.
                    labels.Add(profile.ObserveFamilyDirectionsOnClosedBars
                        ?label with {PositionId=FormattableString.Invariant($"{label.PositionId}/{label.Side}")}:label);
                    Count("MATURED_RECONCILED_LABEL");
                }
                else
                {
                    if(trip.CrossedUnknownHistory)Count("UNVERIFIED_PRICE_PATH");
                    if(episode.ReconciledModelEpisodes.Length==0)Count("NO_RECONCILED_MONETARY_OUTCOME");
                }
            }

            // Sample at the close-based hourly clock, rotate between offers
            // with a pre-outcome ordering, and observe at most one episode per
            // symbol at a time. Co-moving markets still share calendar days.
            bool broad=profile.ObserveFamilyDirectionsOnClosedBars;
            bool rotating=profile.UseRotatingOpportunityObservationClock;
            bool nativeClock=profile.UseMechanismOpportunityObservationClock;
            if(!rotating&&!nativeClock&&(!broad||profile.CompeteEconomicFamilies)&&frame.At%3_600_000L!=EurOffset)return;
            using var signalProfile=NativeEconomicProfiler.Measure("observer.discover_and_admit");
            var describe=descriptor??=ResearchEpisode();
            foreach(var market in frame.Markets)
            {
                if(rotating)
                {
                    if(!NativeOpportunityObservationClock.IsScheduled(market.Symbol,frame.At))continue;
                    Count("ROTATING_OBSERVED_PHASE_"+(frame.At%3_600_000L/300_000L));
                }
                if(nativeClock&&!NativeOpportunityObservationClock.AnyFamilyScheduled(market.Symbol,frame.At))continue;
                var offers=describe.DescribeEurGeneral(market,frame.At,frame);
                if(nativeClock)
                {
                    Count("MECHANISM_DISCOVERY_CALLS");
                    Count("MECHANISM_PRE_SCHEDULE_OFFERS",offers.Length);
                    offers=offers.Where(o=>NativeOpportunityObservationClock.IsFamilyScheduled(market.Symbol,o.Family,frame.At)).ToArray();
                    foreach(var offer in offers)Count("MECHANISM_SCHEDULED_"+offer.Family+"_PHASE_"+(frame.At%3_600_000L/300_000L));
                }
                Count("SIGNALS",offers.Length);
                if(offers.Length==0)continue;
                if(!broad&&active.ContainsKey(new(market.Symbol,"",0)))
                {Count("SAME_SYMBOL_OVERLAP_EXCLUDED",offers.Length);continue;}
                var candidates=broad?offers:offers.OrderBy(o=>EerHash(FormattableString.Invariant($"{frame.At}/{o.Symbol}/{o.Family}/{o.Side}")),
                    StringComparer.Ordinal).Take(1).ToArray();
                foreach(var chosen in candidates)
                {
                    var key=broad?new ObserverEpisodeKey(market.Symbol,chosen.Family,chosen.Side):new(market.Symbol,"",0);
                    if(active.ContainsKey(key))
                    {Count("SAME_FAMILY_DIRECTION_OVERLAP_EXCLUDED");continue;}
                    var episode=ResearchEpisode();
                    using (NativeEconomicProfiler.Measure("observer.admission"))
                        source.Advance(episode,frame with {ObservationEpisodeOnly=true,OpportunityToObserve=chosen},markets,scenario,stress);
                    if(episode.ModelSummary.PendingIntents>0)
                    {
                        Admit(key,episode);
                        Count("ISOLATED_MINIMUM_VOLUME_ADMISSION");
                    }
                    else
                    {
                        Count("NOT_CONTRACTUALLY_OR_MONETARILY_ADMITTED");
                        foreach(var (reason,count) in episode.ResearchDecisionCounts)Count(reason,count);
                    }
                }
            }
            maxConcurrent=Math.Max(maxConcurrent,active.Keys.Select(k=>k.Symbol).Distinct(StringComparer.Ordinal).Count());
            maxConcurrentEpisodes=Math.Max(maxConcurrentEpisodes,active.Count);
        }

        public object Progress()=>new {ObservedThrough=observedThrough,Signals=results.GetValueOrDefault("SIGNALS"),
            MaturedLabels=labels.Count,ActiveEpisodes=active.Count};

        public NativeEurCalibration Export()
        {
            using var exportProfile=NativeEconomicProfiler.Measure("observer.export");
            var matured=labels.OrderBy(x=>x.ClosedAt).ThenBy(x=>x.PositionId,StringComparer.Ordinal).ToArray();
            return new NativeEurCalibration(observedThrough,GeneralSha(JsonSerializer.SerializeToUtf8Bytes(matured,Json)),matured)
            {
                FundingScenarioId=scenario,OpportunitySchema=NativeUnifiedPortfolioEngine.EurGeneralSchema,
                DevelopmentGeometry=profile.GeometryIdentity,OpportunityEpisodeLabels=true
            };
        }

        public object Report()=>new {Counts=results,RightCensoredEpisodes=active.Count,
            SimultaneousSymbolsMaximum=maxConcurrent,SimultaneousEpisodesMaximum=maxConcurrentEpisodes,
            Observation=profile.UseMechanismOpportunityObservationClock?"MECHANISM_NATIVE_PHASE_V1":profile.UseRotatingOpportunityObservationClock?"ROTATING_HOURLY_BUDGET_M5_PHASE_V1":profile.ObserveFamilyDirectionsOnClosedBars
                ?"CLOSED_M5_GRID_ONE_MINIMUM_VOLUME_EPISODE_PER_SYMBOL_FAMILY_DIRECTION"
                :"ISOLATED_ONE_CONTRACTUAL_MINIMUM_VOLUME_EPISODE",
            CountedAsSharedBookRoundTrips=false,IndependentSamples=false,Labels=Export().Outcomes.Select(l=>new
            {l.PositionId,l.Family,l.Side,l.DecisionAt,l.ClosedAt,l.AvailableAt,l.GrossEur,l.NetEur,l.RiskEur,Symbol=l.Context?.Symbol})};
    }

    static object EconomicStudyDetails(NativeUnifiedPortfolioEngine book,EerEvidence source,
        Dictionary<string,EerStream> markets,NativeEurCalibration? calibration=null)
    {
        using var detailsProfile=NativeEconomicProfiler.Measure("replay.economic_details");
        var trips=book.CompleteModelTrips;
        var reconciled=book.ReconciledModelEpisodes.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
        var included=calibration?.Outcomes.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
        var exposures=book.FundingExposureSnapshot();
        var outstanding=exposures.Where(w=>!w.ExactInLedger).Select(w=>
        {
            var terms=markets[w.Symbol].Source.Market.DatedDevelopment!;
            var contract=terms.Contract;
            long through=w.ClosedAt??book.LastObservationAt;
            var charges=new List<object>();
            for(long? at=NativeBrokerContractCosts.NextScheduledSwapCharge(contract,w.FromExclusive);at<=through;
                at=NativeBrokerContractCosts.NextScheduledSwapCharge(contract,at.Value))
            {
                var evidence=source.Charge(w.Symbol,contract.QuoteAsset,at.Value);
                charges.Add(new {At=at,HasRolloverBid=evidence.Bid.HasValue,HasRolloverConversion=evidence.QuoteToEur is not null});
            }
            return new {w.PositionId,w.Symbol,w.Side,w.Units,w.FromExclusive,w.ClosedAt,Through=through,
                w.BookedSignedEur,w.AdditionalDebitCeilingEur,contract.SwapCalculationType,contract.SwapPeriodHours,
                ContractRateAvailable=(w.Side>0?contract.LongSwap:contract.ShortSwap).HasValue,
                contract.ChargeSwapAtWeekends,contract.SkipSwapPeriods,contract.TripleSwapWeekday,
                contract.QuoteAsset,terms.AccountSwapFree,terms.MoneyDigits,ChargeEvidence=charges};
        }).ToArray();
        var admissions=book.OriginalModelEvents.Where(e=>e.Kind=="REQUEST_OPEN").ToArray();
        var fills=book.OriginalModelEvents.Where(e=>e.Kind=="OPEN_FILL").ToDictionary(e=>e.PositionId,StringComparer.Ordinal);
        var conditional=new List<object>();
        if(book.UsesClosedSessionFundingQuotes)
            foreach(var window in exposures.Where(x=>x.ExactInLedger))
            {
                var terms=markets[window.Symbol].Source.Market.DatedDevelopment!;
                var basis=new Dictionary<(string Symbol,long ChargeAt),long>();
                long through=window.ClosedAt??book.LastObservationAt;
                if(source.ModeledFunding(terms,window,through,basis) is decimal amount && basis.Count>0)
                    conditional.Add(new {window.PositionId,window.Symbol,window.Side,window.FromExclusive,window.ClosedAt,
                        AmountAtOriginalScale=amount,ScenarioBookedEur=window.BookedSignedEur,QuoteBasis=StaleRolloverWitness(basis)});
            }
        return new
        {
            MarginMaxima=book.EurMarginMaxima,MarginExceedances=book.EurMarginExceedances,
            OutstandingFunding=outstanding,ClosedSessionFunding=conditional,Activity=book.EurDecisionActivity,
            EquityPath=book.CommonBookEquityPath.Select(x=>new
            {
                x.At,x.CashEur,EquityEur=x.FundingCapital?.ConditionalEquityEur,x.UsedMarginEur,
                PendingMarginEur=x.FundingCapital?.PendingOpenMarginEur,x.Held,x.Pending,x.Completed,
                Drawdown=x.FundingCapital?.MaximumSampledFundingAdjustedDrawdown,
                FundingWindowsWithoutCeiling=x.FundingCapital?.ConditionalUnmodeledDebitCeilingEur is null
                    ? x.FundingCapital?.OutstandingHeldWindows+x.FundingCapital?.OutstandingClosedWindows:null
            }),
            Admissions=admissions.Select(a=>new {a.PositionId,a.Symbol,a.Side,a.Units,DecisionAt=a.At,
                FillAt=fills.GetValueOrDefault(a.PositionId)?.At}),
            Episodes=trips.Select(t=>
            {
                var entry=t.EconomicEntry;
                var settlement=reconciled.GetValueOrDefault(t.PositionId);
                var net=settlement?.Evidence.ClosedNetEur;
                decimal? grossLoss=t.GrossEur<0m?-t.GrossEur:0m;
                decimal? costs=t.Integrated is { } c?c.CommissionsEur+c.SpreadEur+c.SlippageEur+c.ConversionEur:null;
                return new {t.PositionId,t.Symbol,t.Family,t.Side,t.OpenAt,t.CloseAt,t.Units,
                    t.ExitReason,t.GrossEur,NetEur=net,ReconciledAt=settlement?.AvailableAt,
                    ReservedRiskAtAdmissionEur=entry?.AdmissionReservedRiskEur,
                    ReservedRiskAtFillEur=entry?.ReservedRiskEur,RiskChangeAtFillEur=entry?.ReservedRiskEur-entry?.AdmissionReservedRiskEur,
                    LossBeyondReserveEur=net is decimal n&&entry is not null?Math.Max(0m,-n-entry.ReservedRiskEur):(decimal?)null,
                    GrossLossEur=grossLoss,ExplicitExecutionCostsEur=costs,
                    ReconciledFinancingEur=net-t.GrossEur+costs,t.CrossedUnknownHistory,t.StopExecution,
                    LearningEligibleAtEnd=included?.ContainsKey(t.PositionId),
                    LearningExclusions=new[]{settlement is null?"UNRECONCILED_MONETARY_OUTCOME":null,
                        t.CrossedUnknownHistory?"UNVERIFIED_PRICE_PATH":null}.OfType<string>().ToArray()};
            })
        };
    }

    static object StaleRolloverWitness(Dictionary<(string Symbol,long ChargeAt),long> basis) => basis
        .OrderBy(p=>p.Key.ChargeAt).ThenBy(p=>p.Key.Symbol,StringComparer.Ordinal)
        .Select(p=>new {p.Key.Symbol,p.Key.ChargeAt,LastOfficialSessionClock=p.Value}).ToArray();
}
