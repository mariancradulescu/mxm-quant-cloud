using Mxm.Core;
internal static partial class Program
{
    const string ContinuousObserverStudy="OWNER_ANNUAL_CONTINUOUS_OBSERVER_COMMON_BOOK_1";
    const string ContinuousObserverPrefix="CONTINUOUS_SHADOW_";
    sealed record ContinuousExpiry(long At,long Origin,string Id,string Gate);
    sealed record ContinuousLineage(long At,string Id,string Stage,string[] Sources,decimal Weight,long LatestAvailableAt,long OldestAvailableAt);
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
    }
    sealed partial class Book
    {
        Dictionary<(string,int,int,long),ContinuousExpiry>? continuousExpiry;
        HashSet<(string,int,int,long)>? continuousExecutedOrigins;
        List<ContinuousLineage>? continuousLineage;
        public void EnableContinuousTracking()
        {
            Check(!IsIndependentObservation&&continuousExpiry is null,"CONTINUOUS_TRACKING_COMMON_BOOK_ONLY");
            continuousExpiry=new();continuousLineage=new();continuousExecutedOrigins=new();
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
            if(stage=="FILL")continuousExecutedOrigins!.Add((offer.Symbol,offer.H,offer.Side,offer.ForecastOrigin>0?offer.ForecastOrigin:offer.At));
            var rows=(offer.Cycles??Array.Empty<NativeCompleteCycleSample>()).Where(x=>IsGenerated(x.Outcome)).ToArray();
            if(rows.Length==0)return;
            Check(rows.All(x=>x.Outcome.AvailableAt<at&&x.Outcome.OriginAt<(offer.ForecastOrigin>0?offer.ForecastOrigin:offer.At)),
                "CONTINUOUS_OBSERVER_NO_LOOKAHEAD");
            continuousLineage.Add(new(at,id,stage,rows.Select(x=>x.Outcome.Id).ToArray(),
                rows.Sum(x=>x.Weight),rows.Max(x=>x.Outcome.AvailableAt),rows.Min(x=>x.Outcome.AvailableAt)));
        }
        public void WriteContinuousLineage(string path)=>Write(path,continuousLineage??new List<ContinuousLineage>());
        public object ContinuousConsumption()
        {
            var rows=continuousLineage??new List<ContinuousLineage>();
            var fills=rows.Where(x=>x.Stage=="FILL").ToArray();
            var requests=rows.Where(x=>x.Stage=="REQUEST").ToArray();
            var ids=fills.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            return new{Requests=requests.Length,Fills=fills.Length,CompleteCycles=ownCycles.Count(x=>ids.Contains(x.Id)),
                DistinctGeneratedSources=rows.SelectMany(x=>x.Sources).Distinct(StringComparer.Ordinal).Count(),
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
        long potential,available,unavailable,matchedCommon,sampledBefore,capacityOmitted,notSelected;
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
            foreach(var s in seeds)Check(ids.Add(s.Id),"CONTINUOUS_OBSERVER_SEED_ID");
            common.EnableContinuousTracking();
        }
        public void Update(Tick tick)=>observation.Update(tick);
        void Complete(long at)
        {
            if(active is null||active.ObservationActive)return;
            var outcome=active.CompletedObservation();
            bool accepted=outcome is not null&&ExactMatureObservation(outcome,at);
            if(accepted)
            {
                var row=outcome!;
                Check(ids.Add(row.Id)&&!commonEnvironment.IndependentCycles.Any(x=>x.Id==row.Id),
                    "CONTINUOUS_OBSERVER_DUPLICATE_ID");
                generated.Add(row);observation.IndependentCycles.Add(row);commonEnvironment.IndependentCycles.Add(row);
            }
            terminals.Add(new{At=at,Identity=activeKey,Matured=accepted,Lifecycle=active.ObservationLifecycle()});
            witnesses.Add(new{At=at,Identity=activeKey,Matured=accepted,Outcome=outcome,Path=active.ObservationReconstructedPath()});
            active.DisposeObservationJournals();active=null;activeKey=null;
        }
        public void BeforeClock(long at)
        {
            observation.ObserveFundingAt(at);
            if(active is not null){active.Clock(at);Complete(at);}
        }
        public void AfterClock(long at)
        {
            if(at%Hour!=15000)return;
            scheduled++;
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
            var offers=allOffers.Where(o=>!common.SelectedForContinuousObservation(o)).ToArray();
            int selectedCommon=allOffers.Count-offers.Length;
            var unsampled=offers.Where(o=>!sampledOrigins.Contains((o.Symbol,o.H,o.Side,o.ForecastOrigin>0?o.ForecastOrigin:o.At))).ToArray();
            int previouslySampled=offers.Length-unsampled.Length;
            potential+=combinations;available+=allOffers.Count;unavailable+=missing;
            matchedCommon+=selectedCommon;sampledBefore+=previouslySampled;
            void RecordFunnel(int capacity,int attemptedNow,int remaining,int issuedNow)
            {
                Check(allOffers.Count==selectedCommon+previouslySampled+capacity+attemptedNow+remaining,
                    "CONTINUOUS_OFFER_SELECTION_CONSERVATION");
                capacityOmitted+=capacity;notSelected+=remaining;
                funnel.Add(new{At=at,Combinations=combinations,Available=allOffers.Count,Unavailable=missing,
                    UnavailableCauses=causes,MatchedCommon=selectedCommon,PreviouslySampled=previouslySampled,
                    CapacityOmitted=capacity,Attempted=attemptedNow,NotSelected=remaining,Issued=issuedNow,
                    Refused=attemptedNow-issuedNow});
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
                attempts.Add(new{At=at,Identity=id,o.Symbol,o.H,o.Side,x.Origin,x.Origins,x.Days,
                    Selection="NO_MATCHING_COMMON_OPEN_INTENT",PriorExpiry=x.Expiry,Issued=ok,Gate=refusal,
                    CommonResources=resources,CounterfactualFeasibilityReferenceEur=300,ActualFundsTransferred=false});
                if(ok)
                {
                    Check(sampledOrigins.Add((o.Symbol,o.H,o.Side,x.Origin)),"CONTINUOUS_OBSERVER_DUPLICATE_ORIGIN");
                    active=candidate;activeKey=id;issued++;issuedNow=1;break;
                }
                candidate.DisposeObservationJournals();
            }
            RecordFunnel(0,attemptsNow,ordered.Length-attemptsNow,issuedNow);
        }
        public void Tick(long at){if(active is not null){active.Tick(at);Complete(at);}}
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
            Write(Path.Combine(output,"continuous-observer-summary.json"),new{Study=ContinuousObserverStudy,Complete=complete,
                Scheduled=scheduled,OccupiedClocks=occupied,WithoutEligibleOfferClocks=withoutOffer,Attempted=attempts.Count,Issued=issued,
                PotentialCombinations=potential,AvailableOffers=available,UnavailableOffers=unavailable,MatchedCommonOffers=matchedCommon,
                PreviouslySampledOffers=sampledBefore,CapacityOmittedOffers=capacityOmitted,NotSelectedOffers=notSelected,
                RefusedAttempts=attempts.Count-issued,UnqualifiedTerminals=terminals.Count-generated.Count,
                DistinctEconomicOpportunityCountCertified=false,
                Matured=generated.Count,Positive=generated.Count(x=>x.NetEur>0),Negative=generated.Count(x=>x.NetEur<0),Zero=generated.Count(x=>x.NetEur==0),
                Censored=active is not null,ByMonth=generated.GroupBy(x=>DateTimeOffset.FromUnixTimeMilliseconds(x.AvailableAt).ToString("yyyy-MM"))
                    .Select(g=>new{Month=g.Key,Matured=g.Count()}).OrderBy(x=>x.Month).ToArray(),
                ActualConsumption=common.ContinuousConsumption(),ObserverCashTransferred=false,ObserverProfitIncluded=false,
                CounterfactualOnly=true,OneActiveObservation=true,ForecastRefitted=false,CapitalResets=0,Orders=0,AnnualQualification=false});
        }
        public void Dispose()=>active?.DisposeObservationJournals();
    }
}
