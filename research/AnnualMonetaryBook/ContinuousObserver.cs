using Mxm.Core;
internal static partial class Program
{
    const string ContinuousObserverStudy="OWNER_ANNUAL_CONTINUOUS_OBSERVER_COMMON_BOOK_1";
    const string ContinuousObserverPrefix="CONTINUOUS_SHADOW_";
    sealed record ContinuousExpiry(long At,long Origin,string Id,string Gate);
    sealed record ContinuousSourceWeight(string Id,decimal Weight,long AvailableAt,long OriginAt);
    sealed record ContinuousFillOrigin(long At,string Id);
    sealed record ContinuousSelection(long Sequence,long At,string Id,string Stage,string Symbol,int H,int Side,long Origin,ContinuousSourceWeight[] SourceWeights);
    sealed record ContinuousLineage(long Sequence,long At,string Id,string Stage,string[] Sources,decimal Weight,long LatestAvailableAt,long OldestAvailableAt,
        string Symbol,int H,int Side,long Origin,ContinuousSourceWeight[] SourceWeights);
    static (string Symbol,int H,int Side,long Origin) ContinuousOrigin(Offer o)=>
        (o.Symbol,o.H,o.Side,o.ForecastOrigin>0?o.ForecastOrigin:o.At);
    static (string Symbol,int H,int Side,long Origin) ContinuousOrigin(NativeCompleteCycleOutcome row)=>
        (row.Symbol,row.Horizon,row.Side,row.OriginAt);
    static bool ContinuousPriorWitness(NativeCompleteCycleOutcome row,long at,bool includeClock=false)=>
        !IsGenerated(row)&&row.MonetaryComplete&&row.BookDomain==NativeResearchMonetaryScenario.Domain&&
        row.OriginAt<=row.OpenedAt&&row.OpenedAt<row.ClosedAt&&row.ClosedAt<=row.AvailableAt&&
        (includeClock?row.AvailableAt<=at:row.AvailableAt<at)&&row.Units>0&&row.InitialRiskEur>0&&
        Math.Abs(row.GrossEur-row.SpreadEur-row.SlippageEur-row.CommissionsEur-row.ConversionEur+
            row.SignedFinancingEur-row.NetEur)<=.00000000000000000001m;
    static bool IsGenerated(NativeCompleteCycleOutcome row)=>row.Id.StartsWith(ContinuousObserverPrefix,StringComparison.Ordinal)&&
        !row.CurrentPolicy&&row.PolicySource==IndependentObservationPolicy;
    static bool ExactMatureObservation(NativeCompleteCycleOutcome row,long at)=>IsGenerated(row)&&row.MonetaryComplete&&
        row.BookDomain==NativeResearchMonetaryScenario.Domain&&row.OriginAt<=row.OpenedAt&&row.OpenedAt<row.ClosedAt&&
        row.ClosedAt<=row.AvailableAt&&row.AvailableAt<=at&&row.Units>0&&row.InitialRiskEur>0&&
        Math.Abs(row.GrossEur-row.SpreadEur-row.SlippageEur-row.CommissionsEur-row.ConversionEur+
            row.SignedFinancingEur-row.NetEur)<=.00000000000000000001m;
    static void VerifyContinuousObserver()
    {
        const long day=86400000;
        var row=new NativeCompleteCycleOutcome(ContinuousObserverPrefix+"1-P1","X",1,1,day,day+1,day+2,day+3,
            1m,2m,3m,.4m,.1m,.2m,.1m,-.2m,2m,NativeResearchMonetaryScenario.Domain,IndependentObservationPolicy,new string('a',64),true,false);
        Check(ExactMatureObservation(row,day+3)&&!ExactMatureObservation(row,day+2)&&
            !ExactMatureObservation(row with{CurrentPolicy=true},day+3)&&!ExactMatureObservation(row with{NetEur=9m},day+3),
            "CONTINUOUS_OBSERVER_MATURITY_AND_COST");
        NativeCompleteCycleSample[] Sample(long at)=>NativeCausalMonetaryCalibration.SelectCompleteCycles(new[]{row},"X",1,1,at,at,
            NativeResearchMonetaryScenario.Domain,1,1);
        Check(Sample(day+3).Length==0&&Sample(day+4).Length==1,"CONTINUOUS_OBSERVER_STRICT_LATER_USE");
        var prior=row with{Id="fixture-reference",PolicySource="REFERENCE"};
        Check(!ContinuousPriorWitness(prior,day+2,true)&&!ContinuousPriorWitness(prior,day+3)&&
            ContinuousPriorWitness(prior,day+3,true)&&ContinuousPriorWitness(prior,day+4)&&
            !ContinuousPriorWitness(prior with{NetEur=9m},day+4)&&!ContinuousPriorWitness(row,day+4)&&
            ContinuousOrigin(prior)==ContinuousOrigin(row)&&ContinuousOrigin(prior with{OriginAt=day-1})!=ContinuousOrigin(row),
            "CONTINUOUS_OBSERVER_CAUSAL_PRIOR_ORIGIN");
    }
    sealed partial class Book
    {
        Dictionary<(string,int,int,long),ContinuousExpiry>? continuousExpiry;
        HashSet<(string,int,int,long)>? continuousExecutedOrigins;
        List<ContinuousLineage>? continuousLineage;
        RecordJournal<ContinuousSelection>? continuousSelections;
        Dictionary<(string,int,int,long),List<ContinuousFillOrigin>>? continuousActualFills;
        public void EnableContinuousTracking()
        {
            Check(!IsIndependentObservation&&continuousExpiry is null,"CONTINUOUS_TRACKING_COMMON_BOOK_ONLY");
            continuousExpiry=new();continuousLineage=new();continuousSelections=new(Path.Combine(work,"spool",name+"-continuous-selection.jsonl"),J);continuousExecutedOrigins=new();continuousActualFills=new();
        }
        void TrackContinuousExpiry(long at,Intent intent,string gate)
        {
            if(continuousExpiry is null)return;
            var o=intent.Source;
            long origin=o.ForecastOrigin>0?o.ForecastOrigin:o.At;
            continuousExpiry[(o.Symbol,o.H,o.Side,origin)]=new(at,origin,intent.Id,gate);
        }
        public ContinuousExpiry? PriorContinuousExpiry(Offer o,long at)
        {
            long origin=o.ForecastOrigin>0?o.ForecastOrigin:o.At;
            var expiry=continuousExpiry?.GetValueOrDefault((o.Symbol,o.H,o.Side,origin));
            return expiry is not null&&expiry.At<=at?expiry:null;
        }
        public bool SelectedForContinuousObservation(Offer o)
        {
            long origin=o.ForecastOrigin>0?o.ForecastOrigin:o.At;
            bool Same(Offer candidate)=>candidate.Symbol==o.Symbol&&candidate.H==o.H&&candidate.Side==o.Side&&
                (candidate.ForecastOrigin>0?candidate.ForecastOrigin:candidate.At)==origin;
            return continuousExecutedOrigins?.Contains((o.Symbol,o.H,o.Side,origin))==true||
                pending.Values.Any(p=>!p.Close&&Same(p.Source))||
                held.Values.Any(h=>h.Source.Symbol==o.Symbol&&h.Source.H==o.H&&h.Source.Side==o.Side&&h.InitialOrigin==origin)||
                ownCycles.Any(r=>r.Symbol==o.Symbol&&r.Horizon==o.H&&r.Side==o.Side&&r.OriginAt==origin);
        }
        public object ContinuousCommonResources(long at)
        {
            var s=ledger.Summary(at);
            return new{s.CashEur,s.LiquidationEquityEur,s.FreeMarginEur,Held=s.OpenPositions,Pending=s.PendingIntents,
                ReservedRiskEur=ReservedRisk(),PendingMarginEur=PendingMargin()};
        }
        void TrackContinuousConsumption(long at,string id,Offer offer,string stage)
        {
            if(continuousLineage is null)return;
            if(stage=="FILL")
            {
                var key=ContinuousOrigin(offer);
                continuousExecutedOrigins!.Add(key);
                if(!continuousActualFills!.TryGetValue(key,out var fills))continuousActualFills.Add(key,fills=new());
                fills.Add(new(at,id));
            }
            var rows=(offer.Cycles??Array.Empty<NativeCompleteCycleSample>()).Where(x=>IsGenerated(x.Outcome)).ToArray();
            var selected=(offer.Cycles??Array.Empty<NativeCompleteCycleSample>());
            long ordinal=continuousSelections!.Count+1L;
            continuousSelections.Add(new(ordinal,at,id,stage,offer.Symbol,offer.H,offer.Side,ContinuousOrigin(offer).Origin,
                selected.Select(x=>new ContinuousSourceWeight(x.Outcome.Id,x.Weight,x.Outcome.AvailableAt,x.Outcome.OriginAt)).ToArray()));
            if(rows.Length==0)return;
            Check(rows.All(x=>x.Outcome.AvailableAt<at&&x.Outcome.OriginAt<(offer.ForecastOrigin>0?offer.ForecastOrigin:offer.At)),
                "CONTINUOUS_OBSERVER_NO_LOOKAHEAD");
            continuousLineage.Add(new(ordinal,at,id,stage,rows.Select(x=>x.Outcome.Id).ToArray(),
                rows.Sum(x=>x.Weight),rows.Max(x=>x.Outcome.AvailableAt),rows.Min(x=>x.Outcome.AvailableAt),
                offer.Symbol,offer.H,offer.Side,ContinuousOrigin(offer).Origin,
                rows.Select(x=>new ContinuousSourceWeight(x.Outcome.Id,x.Weight,x.Outcome.AvailableAt,x.Outcome.OriginAt)).ToArray()));
        }
        public ContinuousFillOrigin[] ContinuousActualOriginFills(NativeCompleteCycleOutcome row)=>
            continuousActualFills?.GetValueOrDefault(ContinuousOrigin(row))?.ToArray()??Array.Empty<ContinuousFillOrigin>();
        public void WriteContinuousLineage(string path)=>Write(path,continuousLineage??new List<ContinuousLineage>());
        public void WriteContinuousAuthority(string root)
        {
            Write(Path.Combine(root,"continuous-observer-common-authority.json"),continuousSelections!);
            Write(Path.Combine(root,"continuous-observer-common-events.json"),facts.Where(x=>x.Kind is "REQUEST_OPEN" or "OPEN_FILL").ToArray());
        }
        public void DisposeContinuousAuthority()=>continuousSelections?.Dispose();
        public object ContinuousMaturePath(NativeCompleteCycleOutcome? outcome)=>new{
            Requests=facts.Where(x=>x.Kind=="REQUEST_OPEN").ToArray(),
            Fills=facts.Where(x=>x.Kind=="OPEN_FILL").ToArray(),
            Closures=ledger.ClosedFragments().ToArray(),
            Reconciled=outcome is null?null:ledger.ReconciledFragments(outcome.Id,outcome.AvailableAt)};
        public object ContinuousConsumption()
        {
            var rows=continuousLineage??new List<ContinuousLineage>();
            var fills=rows.Where(x=>x.Stage=="FILL").ToArray();
            var requests=rows.Where(x=>x.Stage=="REQUEST").ToArray();
            var ids=fills.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            return new{NativeSelections=continuousSelections!.Count,Requests=requests.Length,Fills=fills.Length,CompleteCycles=ownCycles.Count(x=>ids.Contains(x.Id)),
                DistinctGeneratedSources=requests.Concat(fills).SelectMany(x=>x.Sources).Distinct(StringComparer.Ordinal).Count(),
                SupportSelectionOccurrences=rows.Count(x=>x.Stage=="SUPPORT_SELECTED"),
                DistinctSupportSelectedSources=rows.Where(x=>x.Stage=="SUPPORT_SELECTED").SelectMany(x=>x.Sources).Distinct(StringComparer.Ordinal).Count(),
                RequestWeightMass=requests.Sum(x=>x.Weight),FillWeightMass=fills.Sum(x=>x.Weight),
                EconomicCausalAttributionCertified=false};
        }
    }
    // Historical counterfactual only. Isolated reference feasibility witnesses
    // have no monetary effect on the common book, apart from later mature labels.
    sealed class ContinuousObserver:IDisposable
    {
        readonly string work,output;
        readonly EnvironmentData observation,commonEnvironment;
        readonly Book common;
        readonly List<NativeCompleteCycleOutcome> generated=new();
        readonly List<object> attempts=new(),terminals=new(),witnesses=new(),funnel=new();
        long potential,available,unavailable,matchedCommon,sampledBefore,knownBefore,capacityOmitted,notSelected;
        readonly Dictionary<(string,int,int,long),NativeCompleteCycleOutcome[]> priorOrigins;
        readonly HashSet<string> referenceIds;
        readonly System.Diagnostics.Stopwatch lifetime=System.Diagnostics.Stopwatch.StartNew();
        readonly long initialAllocatedBytes=GC.GetTotalAllocatedBytes(false);
        long offerClockTicks,lastObservedAt;
        readonly Dictionary<(string,int,int),int> attempted=new();
        readonly HashSet<(string,int,int,long)> sampledOrigins=new();
        readonly HashSet<string> ids=new(StringComparer.Ordinal);
        Book? active;
        long scheduled,occupied,issued,withoutOffer,ordinal;
        string? activeKey;
        public ContinuousObserver(string work,string output,EnvironmentData observation,EnvironmentData commonEnvironment,
            Book common,NativeCompleteCycleOutcome[] seeds,Frozen[] context)
        {
            this.work=work;this.output=output;this.observation=observation;this.commonEnvironment=commonEnvironment;this.common=common;
            Check(!ReferenceEquals(observation,commonEnvironment),"CONTINUOUS_OBSERVER_DISTINCT_ENVIRONMENT");
            observation.OriginalContextForecasts=context.ToDictionary(x=>(x.Symbol,x.H,x.At,x.Target));
            observation.AnnualConsolidation=true;observation.IndependentCycles.AddRange(seeds);
            referenceIds=observation.ReferenceCycles.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            foreach(var id in referenceIds)Check(ids.Add(id),"CONTINUOUS_OBSERVER_REFERENCE_ID");
            foreach(var s in seeds)Check(ids.Add(s.Id),"CONTINUOUS_OBSERVER_SEED_ID");
            priorOrigins=observation.ReferenceCycles.Concat(seeds).GroupBy(x=>ContinuousOrigin(x))
                .ToDictionary(g=>g.Key,g=>g.ToArray());
            common.EnableContinuousTracking();
        }
        public void Update(Tick tick)=>observation.Update(tick);
        void Complete(long at)
        {
            if(active is null||active.ObservationActive)return;
            var outcome=active.CompletedObservation();
            bool monetaryComplete=outcome is not null&&ExactMatureObservation(outcome,at);
            var prior=outcome is null?Array.Empty<NativeCompleteCycleOutcome>():
                PriorKnown(ContinuousOrigin(outcome),at,true);
            var actual=outcome is null?Array.Empty<ContinuousFillOrigin>():common.ContinuousActualOriginFills(outcome);
            bool accepted=monetaryComplete&&prior.Length==0&&actual.Length==0;
            string disposition=accepted?"NEW_MATURE_ORIGIN":!monetaryComplete?"MONETARY_OR_PATH_INCOMPLETE":
                prior.Length>0?"KNOWN_HISTORICAL_ORIGIN_AT_MATURITY":"COMMON_FILL_BEFORE_MATURITY";
            if(accepted)
            {
                var row=outcome!;
                Check(ids.Add(row.Id)&&!commonEnvironment.IndependentCycles.Any(x=>x.Id==row.Id),
                    "CONTINUOUS_OBSERVER_DUPLICATE_ID");
                generated.Add(row);observation.IndependentCycles.Add(row);commonEnvironment.IndependentCycles.Add(row);
            }
            terminals.Add(new{At=at,Identity=activeKey,Matured=accepted,Disposition=disposition,Lifecycle=active.ObservationLifecycle()});
            witnesses.Add(new{At=at,Identity=activeKey,Matured=accepted,Disposition=disposition,Outcome=outcome,
                PriorHistoricalSources=prior.Select(x=>x.Id).ToArray(),CommonOriginFills=actual,Path=active.ContinuousMaturePath(outcome)});
            active.DisposeObservationJournals();active=null;activeKey=null;
        }
        NativeCompleteCycleOutcome[] PriorKnown((string,int,int,long) key,long at,bool includeClock=false)=>
            priorOrigins.TryGetValue(key,out var rows)?rows.Where(x=>ContinuousPriorWitness(x,at,includeClock)).ToArray():Array.Empty<NativeCompleteCycleOutcome>();
        public void BeforeClock(long at)
        {
            lastObservedAt=at;
            observation.ObserveFundingAt(at);
            if(active is not null){active.Clock(at);Complete(at);}
        }
        public void AfterClock(long at)
        {
            if(at%Hour!=15000)return;
            scheduled++;
            long clockStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            var causes=new Dictionary<string,int>(StringComparer.Ordinal);
            var allOffers=new List<Offer>();
            foreach(var symbol in observation.M.Symbols)
                foreach(int h in new[]{1,2})
                    allOffers.AddRange(observation.BuildAll(symbol,h,at,(_,reason)=>
                    {
                        if(reason!="OFFER_AVAILABLE")causes[reason]=causes.GetValueOrDefault(reason)+1;
                    }));
            int combinations=observation.M.Symbols.Length*4;
            int missing=causes.Values.Sum();
            Check(combinations==allOffers.Count+missing,"CONTINUOUS_OFFER_DISCOVERY_CONSERVATION");
            Check(allOffers.Select(o=>ContinuousOrigin(o)).Distinct().Count()==allOffers.Count,"CONTINUOUS_OFFER_CLOCK_UNIQUE_ORIGIN");
            var historical=allOffers.ToDictionary(o=>ContinuousOrigin(o),o=>PriorKnown(ContinuousOrigin(o),at));
            var classification=new Dictionary<(string,int,int,long),string>();
            foreach(var o in allOffers)
            {
                var key=ContinuousOrigin(o);
                classification.Add(key,common.SelectedForContinuousObservation(o)?"MATCHED_COMMON":
                    sampledOrigins.Contains(key)?"PREVIOUSLY_SAMPLED":historical[key].Length>0?"KNOWN_HISTORICAL_ORIGIN":"UNCLASSIFIED");
            }
            int selectedCommon=classification.Values.Count(x=>x=="MATCHED_COMMON");
            int previouslySampled=classification.Values.Count(x=>x=="PREVIOUSLY_SAMPLED");
            int knownHistorical=classification.Values.Count(x=>x=="KNOWN_HISTORICAL_ORIGIN");
            var unsampled=allOffers.Where(o=>classification[ContinuousOrigin(o)]=="UNCLASSIFIED").ToArray();
            potential+=combinations;available+=allOffers.Count;unavailable+=missing;
            matchedCommon+=selectedCommon;sampledBefore+=previouslySampled;knownBefore+=knownHistorical;
            void RecordFunnel(int capacity,int attemptedNow,int remaining,int issuedNow)
            {
                Check(allOffers.Count==selectedCommon+previouslySampled+knownHistorical+capacity+attemptedNow+remaining,
                    "CONTINUOUS_OFFER_SELECTION_CONSERVATION");
                capacityOmitted+=capacity;notSelected+=remaining;
                foreach(var key in classification.Where(x=>x.Value=="UNCLASSIFIED").Select(x=>x.Key).ToArray())
                    classification[key]=capacity>0?"CAPACITY_OMITTED":"NOT_SELECTED";
                Check(classification.Values.Count(x=>x=="CAPACITY_OMITTED")==capacity&&
                    classification.Values.Count(x=>x=="NOT_SELECTED")==remaining&&
                    classification.Values.Count(x=>x=="ISSUED")==issuedNow&&
                    classification.Values.Count(x=>x=="REFUSED")==attemptedNow-issuedNow,"CONTINUOUS_ORIGIN_FUNNEL_CLASSIFICATION");
                funnel.Add(new{At=at,Combinations=combinations,Available=allOffers.Count,Unavailable=missing,
                    UnavailableCauses=causes,MatchedCommon=selectedCommon,PreviouslySampled=previouslySampled,
                    KnownHistoricalOrigin=knownHistorical,CapacityOmitted=capacity,Attempted=attemptedNow,NotSelected=remaining,Issued=issuedNow,
                    Refused=attemptedNow-issuedNow,OpportunityIdentities=allOffers.Select(o=>
                    {
                        var key=ContinuousOrigin(o);
                        return new{o.Symbol,o.H,o.Side,Origin=key.Origin,Classification=classification[key],
                            PriorHistoricalSources=historical[key].Select(x=>x.Id).ToArray()};
                    }).ToArray()});
                offerClockTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-clockStarted;
            }
            if(active is not null){occupied++;RecordFunnel(unsampled.Length,0,0,0);return;}
            var ordered=unsampled.Select(o=>
            {
                long origin=o.ForecastOrigin>0?o.ForecastOrigin:o.At;
                var group=(o.Symbol,o.H,o.Side);
                var maturity=NativeCausalMonetaryCalibration.SelectCompleteCycles(observation.ReferenceCycles.Concat(observation.IndependentCycles),
                    o.Symbol,o.Side,o.H,origin,at,NativeResearchMonetaryScenario.Domain,1,1);
                var expiry=common.PriorContinuousExpiry(o,at);
                return new{Offer=o,Origin=origin,Group=group,Origins=maturity.Length,Days=maturity.Select(x=>x.Day).Distinct().Count(),
                    Attempts=attempted.GetValueOrDefault(group),Expiry=expiry};
            }).OrderBy(x=>x.Origins>=24&&x.Days>=5).ThenBy(x=>x.Attempts).ThenBy(x=>x.Origins)
              .ThenBy(x=>x.Offer.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Offer.H).ThenBy(x=>x.Offer.Side).ToArray();
            if(ordered.Length==0){withoutOffer++;RecordFunnel(0,0,0,0);return;}
            var resources=common.ContinuousCommonResources(at);
            int attemptsNow=0,issuedNow=0;
            foreach(var x in ordered)
            {
                attemptsNow++;
                var o=x.Offer;attempted[x.Group]=attempted.GetValueOrDefault(x.Group)+1;
                string id=ContinuousObserverPrefix+at+"_"+(++ordinal);
                var candidate=new Book(id,observation,work,output,o.Symbol,continuousObservation:true);
                candidate.Clock(at);
                bool ok=candidate.BeginIndependentObservation(o,at,out var refusal);
                classification[ContinuousOrigin(o)]=ok?"ISSUED":"REFUSED";
                attempts.Add(new{At=at,Identity=id,o.Symbol,o.H,o.Side,x.Origin,x.Origins,x.Days,
                    Selection="NO_MATCHING_COMMON_OPEN_INTENT",PriorExpiry=x.Expiry,Issued=ok,Gate=refusal,
                    CommonResources=resources,CounterfactualFeasibilityReferenceEur=300,CommonFeasibilityCertified=false,ActualFundsTransferred=false});
                if(ok)
                {
                    Check(sampledOrigins.Add((o.Symbol,o.H,o.Side,x.Origin)),"CONTINUOUS_OBSERVER_DUPLICATE_ORIGIN");
                    active=candidate;activeKey=id;issued++;issuedNow=1;break;
                }
                candidate.DisposeObservationJournals();
            }
            RecordFunnel(0,attemptsNow,ordered.Length-attemptsNow,issuedNow);
        }
        public void Tick(long at){lastObservedAt=at;if(active is not null){active.Tick(at);Complete(at);}}
        public void Save(bool complete)
        {
            var root=Path.Combine(work,"protected");Directory.CreateDirectory(root);
            Write(Path.Combine(root,"continuous-observer-generated.json"),generated);
            Write(Path.Combine(root,"continuous-observer-attempts.json"),attempts);
            Write(Path.Combine(root,"continuous-observer-funnel.json"),funnel);
            Write(Path.Combine(root,"continuous-observer-terminals.json"),terminals);
            Write(Path.Combine(root,"continuous-observer-witnesses.json"),witnesses);
            if(active is not null)Write(Path.Combine(root,"continuous-observer-censored.json"),
                new{Identity=activeKey,Lifecycle=active.ObservationLifecycle(),Path=active.ObservationReconstructedPath(),Matured=false});
            common.WriteContinuousLineage(Path.Combine(root,"continuous-observer-common-lineage.json"));
            common.WriteContinuousAuthority(root);
            Write(Path.Combine(root,"continuous-observer-provenance.json"),generated.Select(row=>new{row.Id,row.Symbol,row.Horizon,row.Side,row.OriginAt,row.AvailableAt,
                LaterHistoricalSources=PriorKnown(ContinuousOrigin(row),lastObservedAt,true).Where(x=>x.AvailableAt>row.AvailableAt)
                    .Select(x=>new{x.Id,x.AvailableAt,Source=referenceIds.Contains(x.Id)?"REFERENCE":"SEED"}).ToArray(),
                CommonOriginFills=common.ContinuousActualOriginFills(row),DistinctIndependentOriginCertified=false}).ToArray());
            Write(Path.Combine(output,"continuous-observer-summary.json"),new{Study=ContinuousObserverStudy,Complete=complete,
                Scheduled=scheduled,OccupiedClocks=occupied,WithoutEligibleOfferClocks=withoutOffer,Attempted=attempts.Count,Issued=issued,
                PotentialCombinations=potential,AvailableOffers=available,UnavailableOffers=unavailable,MatchedCommonOffers=matchedCommon,
                PreviouslySampledOffers=sampledBefore,KnownHistoricalOriginOffers=knownBefore,CapacityOmittedOffers=capacityOmitted,NotSelectedOffers=notSelected,
                RefusedAttempts=attempts.Count-issued,UnqualifiedTerminals=terminals.Count-generated.Count,
                DistinctEconomicOpportunityCountCertified=false,
                Matured=generated.Count,Positive=generated.Count(x=>x.NetEur>0),Negative=generated.Count(x=>x.NetEur<0),Zero=generated.Count(x=>x.NetEur==0),
                Censored=active is not null,ByMonth=generated.GroupBy(x=>DateTimeOffset.FromUnixTimeMilliseconds(x.AvailableAt).ToString("yyyy-MM"))
                    .Select(g=>new{Month=g.Key,Matured=g.Count()}).OrderBy(x=>x.Month).ToArray(),
                ActualConsumption=common.ContinuousConsumption(),ObserverCashTransferred=false,ObserverProfitIncluded=false,
                OfferClockElapsedMilliseconds=offerClockTicks*1000d/System.Diagnostics.Stopwatch.Frequency,
                WholeReplayObserverLifetimeMilliseconds=lifetime.ElapsedMilliseconds,ProcessWorkingSetBytesAtSave=System.Environment.WorkingSet,
                ProcessManagedBytesAtSave=GC.GetTotalMemory(false),ProcessAllocatedBytesDuringLifetime=GC.GetTotalAllocatedBytes(false)-initialAllocatedBytes,
                ProcessMetricsIncludeCommonBook=true,CapacityComparisonCertified=false,
                CounterfactualOnly=true,OneActiveObservation=true,ForecastRefitted=false,CapitalResets=0,Orders=0,AnnualQualification=false});
        }
        public void Dispose(){active?.DisposeObservationJournals();common.DisposeContinuousAuthority();}
    }
}
