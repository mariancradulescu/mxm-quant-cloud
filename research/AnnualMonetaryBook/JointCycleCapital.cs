using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IO.Compression;
using Mxm.Core;
internal static partial class Program
{
    static long[] OfferOrigins(Offer offer,bool remaining=false)=>!remaining&&offer.Cycles is {} cycles?
        cycles.Select(x=>x.Outcome.OriginAt).ToArray():offer.Distribution!.Select(x=>x.Origin).ToArray();
    sealed partial class EnvironmentData
    {
        public NativeCompleteCycleOutcome[] ReferenceCycles=Array.Empty<NativeCompleteCycleOutcome>();
        public object? LastCycleOperands;
        public EnvironmentData(string work,bool alternativeFx,string context):this(work,alternativeFx)
        {M=M with{ContextMode=context};ReferenceCycles=Read<NativeCompleteCycleOutcome[]>(Path.Combine(work,"cycle-bank.json"));}
        readonly Dictionary<(string,int,int,long),decimal?[]> cycleContextCache=new();
        public Dictionary<(string,int,long,string),Frozen>? OriginalContextForecasts;
        public decimal?[] CycleContext(string symbol,int side,int horizon,long origin)
        {
            var key=(symbol,side,horizon,origin);
            if(cycleContextCache.TryGetValue(key,out var existing))return existing;
            var values=new decimal?[11];
            if(M.Symbols.Contains(symbol)&&origin>15000&&origin%Hour==15000&&Panel.State(symbol,origin-15000,origin) is {} state)
                Array.Copy(state.Features,values,9);
            if((OriginalContextForecasts??Forecasts).TryGetValue((symbol,horizon,origin,"Endpoint"),out var f)&&f.Adaptive is {} model&&
                model.LatestTrainingAt<origin&&f.LatestFeedbackAt<origin)
            {
                values[9]=side*model.Mean;
                values[10]=side>0?model.PositiveProbability:1m-model.PositiveProbability;
            }
            cycleContextCache.Add(key,values);return values;
        }
        public Offer[] BuildAll(string symbol,int h,long at,Action<int,string>? discovery=null)=>new[]{
            BuildDistribution(symbol,h,at,null,1,discovery is null?null:reason=>discovery(1,reason)),
            BuildDistribution(symbol,h,at,null,-1,discovery is null?null:reason=>discovery(-1,reason))}.OfType<Offer>().ToArray();
        public decimal? CompleteEntryRisk(Offer offer,LedgerQuote q,decimal units,long at)
        {
            var finance=ProjectedFinance(offer.Symbol,at,offer.End,offer.Side,units,at,q);
            if(finance is null)return null;
            return -NativeExecutableEconomics.EstimateNet(q,q,offer.Side,units,
                NativeExecutableEconomics.EntryPrice(q,offer.Side,0),offer.MonetaryRiskStop,0)-Math.Min(0,finance.Value);
        }
        public (decimal[] Nets,decimal[] Weights,long[] Days)? CompleteCycleDistribution(Offer offer,LedgerQuote q,
            decimal units,long at,NativeCompleteCycleSample[] sample)
        {
            if(M.NativeCompleteCycleLearning&&sample.Any(x=>x.Outcome.OriginAt>=offer.ForecastOrigin||
                x.Outcome.AvailableAt>=at||!x.Outcome.MonetaryComplete))
                throw new InvalidDataException("NATIVE_CYCLE_ISSUED_SAMPLE_CAUSALITY");
            if(CompleteEntryRisk(offer,q,units,at) is not decimal risk||risk<=0m)return null;
            decimal costs=NativeExecutableEconomics.EstimateNet(q,q,offer.Side,units,
                NativeExecutableEconomics.EntryPrice(q,offer.Side,0),offer.Side>0?q.Bid:q.Ask,0);
            var financing=new List<decimal>();
            var nets=NativeCausalMonetaryCalibration.RepriceCompleteCycleNet(sample,risk,costs,r=>
            {
                long through=at+r.ClosedAt-r.OpenedAt;
                decimal? value=through>=M.Until?null:ProjectedFinance(offer.Symbol,at,through,offer.Side,units,at,q);
                if(value is decimal known)financing.Add(known);return value;
            });
            if(nets is null)return null;
            LastCycleOperands=new{CurrentRiskEur=risk,CurrentRoundTripCostNetEur=costs,
                ProjectedSignedFinancingEur=financing.ToArray(),SourceIds=sample.Select(x=>x.Outcome.Id).ToArray(),
                HistoricalNetScaled=false,ReferencePolicyTransferAssumption=true,PolicyTransferCertified=false,
                CurrentPolicySourceIds=sample.Where(x=>x.Outcome.CurrentPolicy).Select(x=>x.Outcome.Id).ToArray(),
                LatestAvailableAt=sample.Max(x=>x.Outcome.AvailableAt)};
            return(nets,sample.Select(x=>x.Weight).ToArray(),sample.Select(x=>x.Day).ToArray());
        }
    }
    sealed record JointAllocation(Offer Offer,decimal Units,decimal RiskEur,decimal LowerMeanEur,double LowerLog,MarginalVolumeScenario? Marginal=null,decimal? MarginHours=null,object? PathOperands=null);
    sealed partial class Book
    {
        readonly Dictionary<string,Offer> reallocations=new();
        bool ExpandedVolumeStudy=>name is "EXPANDED_VOLUME_FRONTIER" or "PAIRED_MARGINAL_FRONTIER";
        bool PairedMarginalStudy=>name=="PAIRED_MARGINAL_FRONTIER";
        readonly List<NativeCompleteCycleOutcome> ownCycles=new();
        readonly Dictionary<string,object> completeCycleSupport=new();
        bool CycleLearningEnabled=>env.M.NativeCompleteCycleLearning||name is "JOINT_CYCLE" or "JOINT_CYCLE_MANAGEMENT";
        public object CycleContextCoverage()
        {
            object Describe(IEnumerable<NativeCompleteCycleOutcome> source)
            {
                var rows=source.ToArray();
                var masks=rows.Select(r=>env.CycleContext(r.Symbol,r.Side,r.Horizon,r.OriginAt)
                    .Select((v,i)=>v.HasValue?1<<i:0).Sum()).ToArray();
                return new{Rows=rows.Length,KnownAny=masks.Count(m=>m!=0),KnownLocal=masks.Count(m=>(m&511)!=0),
                    KnownForecast=masks.Count(m=>(m&1536)!=0),MaskCounts=masks.GroupBy(x=>x).OrderBy(g=>g.Key).Select(g=>new{Mask=g.Key,Rows=g.Count()}).ToArray(),
                    OriginalForecastBasis=true};
            }
            return new{Name=name,Reference=Describe(env.ReferenceCycles),Independent=Describe(env.IndependentCycles),Own=Describe(ownCycles)};
        }
        Offer WithCompleteCycles(Offer offer,long at)
        {
            if(!CycleLearningEnabled)return offer;
            long origin=offer.ForecastOrigin>0?offer.ForecastOrigin:offer.At;
            bool contextual=name is "MANAGED_CYCLE_CONTEXT_STRICT" or "MANAGED_CYCLE_CONTEXT_SPARSE" or "MANAGED_CYCLE_CONTEXT_DONOR" or "MANAGED_CYCLE_CONTEXT_LOCAL" or "ANNUAL_DONOR_CONSOLIDATED" or "ANNUAL_H2_OBSERVER_RENEWAL"||env.PathMode==3;
            bool sparse=name is "MANAGED_CYCLE_CONTEXT_SPARSE" or "MANAGED_CYCLE_SPARSE_UNWEIGHTED";
            if(env.PathMode is 1 or 2)return offer;
            int minimumOrigins=env.PathMode==3?1:sparse?8:24,minimumDays=env.PathMode==3?1:sparse?3:5;
            var samples=NativeCausalMonetaryCalibration.SelectCompleteCycles(env.ReferenceCycles.Concat(ownCycles).Concat((env.M.IndependentCycleObservation||name=="OBSERVER_ENRICHED_COMMON"||contextual||sparse)?env.IndependentCycles:Enumerable.Empty<NativeCompleteCycleOutcome>()),
                offer.Symbol,offer.Side,offer.H,origin,at,NativeResearchMonetaryScenario.Domain,minimumOrigins,minimumDays);
            NativeCompleteCycleContextProjection? context=null;
            if(contextual&&samples.Length>0)
            {
                context=NativeCausalMonetaryCalibration.ContextualizeCompleteCycles(samples,env.CycleContext(offer.Symbol,offer.Side,offer.H,origin),
                    r=>env.CycleContext(r.Symbol,r.Side,r.Horizon,r.OriginAt));
                samples=context.Samples;
            }
            // Diagnostic absolute survival of the contextual probability mass.
            // Kish ESS is invariant under uniform decay, hence report both.
            // Existing 7/30-day diagnostic half-lives, no new admission threshold.
            object Recency(int halfLife)
            {
                var weights=samples.Select(s=>(double)s.Weight*Math.Pow(.5,
                    (at-s.Outcome.AvailableAt)/(86400000d*halfLife))).ToArray();
                double mass=weights.Sum(),squares=weights.Sum(w=>w*w);
                return new{HalfLifeDays=halfLife,SurvivingProbabilityMass=mass,
                    EffectiveRows=squares>0?mass*mass/squares:0d};
            }
            completeCycleSupport[offer.Symbol+":"+offer.H+":"+offer.Side+":"+origin+":"+at]=new{At=at,offer.Symbol,offer.H,offer.Side,
                Origin=origin,CompleteCycleOrigins=samples.Length,CompleteCycleDays=samples.Select(x=>x.Day).Distinct().Count(),
                OwnPolicyOrigins=samples.Count(x=>x.Outcome.CurrentPolicy),ReferenceOrigins=samples.Count(x=>!x.Outcome.CurrentPolicy),
                IndependentObservationOrigins=samples.Count(x=>x.Outcome.PolicySource==IndependentObservationPolicy),
                Authority=env.PathMode==3?"MATCHED_PATH_CALIBRATION_CANDIDATE":samples.Length==0?"NO_MATURE_COMPLETE_CYCLE_SUPPORT_ENDPOINT_PRIOR_FALLBACK":"COMPLETE_CYCLE_PROJECTION",
                LastAvailableAt=samples.Length==0?(long?)null:samples.Max(x=>x.Outcome.AvailableAt),
                LatestEconomicOriginAt=samples.Length==0?(long?)null:samples.Max(x=>x.Outcome.OriginAt),
                LatestEconomicOriginAgeMs=samples.Length==0?(long?)null:at-samples.Max(x=>x.Outcome.OriginAt),
                LatestReleaseAgeMs=samples.Length==0?(long?)null:at-samples.Max(x=>x.Outcome.AvailableAt),
                DistinctReleaseDays=samples.Select(x=>x.Outcome.AvailableAt/Day).Distinct().Count(),
                EconomicDayBasis="ORIGIN_DAY",ReferencePolicyTransferCertified=false,
                RecencyDiagnostic=samples.Length==0?null:new[]{Recency(7),Recency(30)},RecencyChangesDecision=false,
                Contextual=contextual,MinimumOrigins=minimumOrigins,MinimumDays=minimumDays,
                ContextMatchedRows=context?.MatchedRows,ContextCompatibleColumns=context?.CompatibleColumns,ContextEffectiveDays=context?.EffectiveDays,
                SourceFeatureMasks=name is "MANAGED_CYCLE_SPARSE_UNWEIGHTED" or "MANAGED_CYCLE_CONTEXT_DONOR"?
                    samples.Select(s=>new{s.Outcome.Id,s.Weight,s.Day,s.Outcome.PolicySource,
                        ContextMask=env.CycleContext(s.Outcome.Symbol,s.Outcome.Side,s.Outcome.Horizon,s.Outcome.OriginAt)
                            .Select((v,i)=>v.HasValue?1<<i:0).Sum()}).ToArray():null};
            if(env.PathMode==3)return offer with{PathCalibration=samples};
            var priced=samples.Length==0?offer:offer with{Cycles=samples,MatureOrigins=samples.Length,
                MatureDays=samples.Select(x=>x.Day).Distinct().Count(),LatestMaturity=samples.Max(x=>x.Outcome.AvailableAt)};
            // Support selection is not an admission, a management action or
            // counterfactual causal attribution. Record exact weights separately.
            if(samples.Length>0)TrackContinuousConsumption(at,offer.Symbol+":"+offer.H+":"+offer.Side+":"+origin+":"+at,priced,"SUPPORT_SELECTED");
            return priced;
        }
        JointAllocation? JointChoice(Offer original,LedgerSummary summary,long at,decimal? projectedEquity=null,
            decimal? projectedFreeMargin=null,decimal releasedRisk=0m,bool hypothetical=false,
            List<JointAllocation>? feasibleVolumes=null,decimal? exactUnits=null,List<JointAllocation>? shadowVolumes=null)
        {
            if(summary.LiquidationEquityEur is not decimal actualEquity||summary.FreeMarginEur is not decimal actualFree||
                RiskPeak(summary) is not decimal peak||env.Quote(original.Symbol,at) is not {} q||at>=original.End)return null;
            var offer=WithCompleteCycles(original,at);
            if(NativeExecutableEconomics.TradeStopReached(offer.Side,offer.Side>0?q.Bid:q.Ask,offer.Stop))return null;
            if(env.M.AnnualContinuitySelection&&(offer.Side*(offer.Target-NativeExecutableEconomics.EntryPrice(q,offer.Side,0))<=0||
                !env.ProspectiveChargeSupport(offer.Symbol,offer.Side,env.TermsBy[offer.Symbol].Terms.Contract.MinimumUnits,at)))return null;
            decimal equity=projectedEquity??actualEquity,free=projectedFreeMargin??actualFree;
            if(equity<=0||free<=0)return null;
            var c=env.TermsBy[offer.Symbol].Terms.Contract;
            decimal reserved=Math.Max(0,ReservedRisk()-releasedRisk),pm=PendingMargin();
            decimal global=.299m*peak-(peak-equity)-reserved;
            decimal budget=Math.Min(equity*.10m,global),margin=PendingMarginHeadroom(free,pm);
            decimal? Risk(decimal units)=>env.CompleteEntryRisk(offer,q,units,at);
            decimal max=NativeContractVolumeSearch.Maximum(c.MinimumUnits,c.VolumeStepUnits,c.MaximumUnits,
                q.MarginPerUnit,budget,margin,Risk);
            if(max<=0m)
            {
                admissions.Add(new{At=at,offer.Symbol,offer.H,offer.Side,Decision="JOINT_WAIT_NO_LEGAL_VOLUME",
                    Hypothetical=hypothetical,EquityEur=equity,FreeMarginEur=free,UnderwritingPeakEur=peak,OtherPendingMarginEur=pm,
                    GlobalRiskBudgetEur=global,AvailableRiskEur=budget,AvailableMarginEur=margin,
                    MinimumUnits=c.MinimumUnits,MinimumRiskEur=Risk(c.MinimumUnits),MinimumMarginEur=c.MinimumUnits*q.MarginPerUnit,
                    IndividualRiskExceeded=Risk(c.MinimumUnits) is decimal ir&&ir>.10m*equity,
                    GlobalRiskExceeded=Risk(c.MinimumUnits) is decimal gr&&gr>global,
                    MarginExceeded=c.MinimumUnits*q.MarginPerUnit>=margin,
                    MonetaryRiskUnknown=Risk(c.MinimumUnits) is null});
                return null;
            }
            var candidates=new HashSet<decimal>{c.MinimumUnits,max};
            for(int j=1;j<=6;j++)
            {
                decimal trial=max/(1<<j);
                if(trial>=c.MinimumUnits)candidates.Add(c.MinimumUnits+Math.Floor((trial-c.MinimumUnits)/c.VolumeStepUnits)*c.VolumeStepUnits);
            }
            int legacyCount=candidates.Count;
            decimal legalGridCount=1m+(max-c.MinimumUnits)/c.VolumeStepUnits;
            if(ExpandedVolumeStudy&&!exactUnits.HasValue&&!hypothetical)
                candidates=RefineLegalVolumes(c.MinimumUnits,c.VolumeStepUnits,max,candidates,64).ToHashSet();
            if(name is "SAMPLED_VOLUME_FRONTIER" or "EXPANDED_VOLUME_FRONTIER" or "PAIRED_MARGINAL_FRONTIER"&&!exactUnits.HasValue&&!hypothetical)
                admissions.Add(new{At=at,offer.Symbol,offer.H,offer.Side,Decision="MARGINAL_LEGAL_GRID_CENSUS",
                    MinimumUnits=c.MinimumUnits,StepUnits=c.VolumeStepUnits,MaximumContractUnits=c.MaximumUnits,
                    MaximumBudgetUnits=max,LegalGridCount=legalGridCount,LegacyCandidates=legacyCount,
                    CandidateCount=candidates.Count,CompleteGrid=candidates.Count==legalGridCount,
                    EconomicOptimumCertified=false});
            if(exactUnits is decimal requested)
            {
                if(requested<c.MinimumUnits||requested>max||(requested-c.MinimumUnits)%c.VolumeStepUnits!=0m)return null;
                candidates.Clear();candidates.Add(requested);
            }
            JointAllocation? chosen=null;
            var baseOffer=offer;
            var targetChoices=exactUnits.HasValue?new[]{offer.Target}:env.PathTargetCandidates(offer,q);
            foreach(decimal units in candidates.OrderBy(x=>x))
            foreach(decimal target in targetChoices)
            {
                offer=baseOffer with{Target=target};
                if(Risk(units) is not decimal risk||risk<=0m||risk>budget||units*q.MarginPerUnit>=margin)continue;
                // Same legal minimum volume and state, distinct distribution support.
                // Compare without replacing complete-cycle admission authority.
                var endpoint=env.PathMode==0&&offer.Cycles is not null&&!hypothetical&&!exactUnits.HasValue&&units==c.MinimumUnits?
                    env.MonetaryDistribution(offer with{Cycles=null},q,units,at):null;
                var endpointUtility=endpoint is {} ep?NativeRobustEconomicUtility.Evaluate(ep.Nets,ep.Weights,ep.Days,equity,true):null;
                var d=env.MonetaryDistribution(offer,q,units,at);if(d is null)continue;
                var u=NativeRobustEconomicUtility.Evaluate(d.Value.Nets,d.Value.Weights,d.Value.Days,equity,true);
                bool feasible=u.LowerMeanEur>0&&double.IsFinite(u.LowerExpectedLog)&&u.LowerExpectedLog>0;
                admissions.Add(new{At=at,offer.Symbol,offer.H,offer.Side,Decision=hypothetical?
                    "JOINT_HYPOTHETICAL_RELEASE_VOLUME":"JOINT_ACTUAL_LEGAL_VOLUME",Units=units,EquityEur=equity,
                    UnderwritingPeakEur=peak,AvailableRiskEur=budget,AvailableMarginEur=margin,CompleteRiskEur=risk,
                     FreeMarginEur=free,OtherPendingMarginEur=pm,CurrentIntentMarginEur=units*q.MarginPerUnit,
                    HypotheticalReleasedRiskEur=releasedRisk,CapitalAlreadyReleased=false,
                    DistributionAuthority=env.PathMode>0?"MATCHED_M15_PATH_CURRENT_TERMS":offer.Cycles is null?"FROZEN_ENDPOINT_RESIDUAL_CURRENT_COSTS":"COMPLETE_REALIZED_CYCLE_RISK_SCALED_GROSS_CURRENT_COSTS",
                    ScenarioNetEur=d.Value.Nets,ScenarioWeights=d.Value.Weights,ScenarioDays=d.Value.Days,
                    ScenarioOrigins=OfferOrigins(offer),u.MeanEur,u.LowerMeanEur,u.DownsideEur,u.PositiveProbability,
                    LowerExpectedLog=double.IsFinite(u.LowerExpectedLog)?(double?)u.LowerExpectedLog:null,
                    u.Days,u.Origins,LatestMaturity=offer.LatestMaturity,Feasible=feasible,
                    CompleteCycleOperands=env.LastCycleOperands,CalendarDistanceHac=true,FormalConfidenceCertified=false,
                    EndpointControl=endpointUtility is {} eu?new{eu.Origins,eu.Days,eu.MeanEur,eu.LowerMeanEur,eu.DownsideEur,
                        LowerExpectedLog=double.IsFinite(eu.LowerExpectedLog)?(double?)eu.LowerExpectedLog:null,
                        Positive=eu.LowerMeanEur>0m&&double.IsFinite(eu.LowerExpectedLog)&&eu.LowerExpectedLog>0d}:null,
                    SameSupportCertified=false,EndpointControlChangedDecision=false});
                if(env.PathMode>0)admissions.Add(new{At=at,offer.Symbol,offer.H,offer.Side,Units=units,Decision="JOINT_PATH_VOLUME_GEOMETRY",TargetChoice=Array.IndexOf(targetChoices,target),u.MeanEur,u.LowerMeanEur,Feasible=feasible,Operands=env.LastPathOperands});
                MarginalVolumeScenario? scenario=null;decimal? marginHours=null;
                if((feasible||shadowVolumes is not null)&&PairedMarginalStudy&&!hypothetical)
                {
                    var gross=offer.Cycles is {} cycles?cycles.Select(x=>x.Outcome.GrossEur/x.Outcome.InitialRiskEur*risk).ToArray():
                        offer.Distribution!.Select(x=>offer.Side*units*(x.ProjectedBid-q.Bid)*(q.EurCredit+q.EurDebit)/2m).ToArray();
                    var hours=offer.Cycles is {} path?path.Select(x=>(x.Outcome.ClosedAt-x.Outcome.OpenedAt)/3600000m).ToArray():
                        gross.Select(_=>(offer.End-at)/3600000m).ToArray();
                    scenario=new(OfferOrigins(offer),d.Value.Days,d.Value.Weights,d.Value.Nets,gross,hours,risk,units*q.MarginPerUnit);
                    if(hours.All(x=>x>0m))marginHours=scenario.Margin*hours.Select((x,i)=>x*d.Value.Weights[i]).Sum()/d.Value.Weights.Sum();
                    // Only the shadow roster receives individual economic refusals.
                    // All quote, contract, funding, legal volume and risk gates above
                    // already applied. Nothing here authorizes a request or release.
                    if(shadowVolumes is not null)
                        shadowVolumes.Add(new(offer with{UnitMargin=q.MarginPerUnit},units,risk,u.LowerMeanEur,u.LowerExpectedLog,
                            scenario,marginHours,env.PathMode>0?env.LastPathOperands:null));
                }
                if(feasible)
                {
                    if(PairedMarginalStudy&&!hypothetical&&!exactUnits.HasValue)
                    {
                        var paired=PairedVolume(scenario!,chosen?.Marginal,equity);
                        admissions.Add(new{At=at,offer.Symbol,offer.H,offer.Side,Decision="PAIRED_MARGINAL_VOLUME",
                            Units=units,ComparatorUnits=chosen?.Units??0m,Comparison=paired,MarginHours=marginHours,
                            GrossBasis=offer.Cycles is null?"ENDPOINT_CURRENT_CONVERSION_PROXY":"CYCLE_RISK_SCALED_GROSS",
                            ConditionalTimeProxy=true,JointOpportunityCostCertified=false,FormalConfidenceCertified=false});
                        if(paired is not {Positive:true}||marginHours is null)continue;
                    }
                    var allocation=new JointAllocation(offer with{UnitMargin=q.MarginPerUnit},units,risk,u.LowerMeanEur,u.LowerExpectedLog,scenario,marginHours,env.PathMode>0?env.LastPathOperands:null);
                    feasibleVolumes?.Add(allocation);
                    if(chosen is null||u.LowerExpectedLog>chosen.LowerLog)chosen=allocation;
                }
            }
            return chosen;
        }
        void RequestAllocation(long at,JointAllocation choice,string reason)
        {
            var offer=choice.Offer with{RiskPerUnit=choice.RiskEur/choice.Units};
            string id=name+"-P"+(++sequence);
            Event(at,"REQUEST_OPEN",id,offer.Symbol,offer.Side,choice.Units,reason:"NATIVE_CONDITIONAL_SELECTION");
            pending[id]=new(id,offer,at,choice.Units,false,"NATIVE_CONDITIONAL_SELECTION");
            if(env.M.AnnualContinuitySelection)RecordContinuityConsumption(offer,"REQUEST_OPEN",id);
            TrackContinuousConsumption(at,id,offer,"REQUEST");
            admissions.Add(new{At=at,Id=id,offer.Symbol,offer.H,offer.Side,Units=choice.Units,Decision="JOINT_REQUEST_OPEN",
                Reason=reason,choice.RiskEur,choice.LowerMeanEur,choice.LowerLog,OriginalForecastAt=offer.ForecastOrigin,
                DistributionAuthority=env.PathMode>0?"MATCHED_M15_PATH_CURRENT_TERMS":offer.Cycles is null?"ENDPOINT_RESIDUAL":"MATURE_COMPLETE_CYCLE",
                ActualFundingAndCapitalRechecked=true,GlobalOptimalityCertified=false});
            if(env.PathMode>0)admissions.Add(new{At=at,Id=id,Decision="JOINT_PATH_REQUEST",Operands=choice.PathOperands});
            if(env.PathMode>0||name is "OBSERVER_REFERENCE_COMMON" or "OBSERVER_ENRICHED_COMMON" or "MANAGED_CYCLE_CONTEXT_STRICT" or "MANAGED_CYCLE_CONTEXT_SPARSE" or "MANAGED_CYCLE_SPARSE_UNWEIGHTED" or "MANAGED_CYCLE_CONTEXT_DONOR" or "MANAGED_CYCLE_CONTEXT_LOCAL" or "ANNUAL_H2_OBSERVER_RENEWAL")
                admissions.Add(new{At=at,Id=id,offer.Symbol,offer.H,offer.Side,Units=choice.Units,Decision="OBSERVER_COMMON_REQUEST_SOURCES",
                    OriginalForecastAt=offer.ForecastOrigin,SourceIds=offer.Cycles?.Select(x=>x.Outcome.Id).ToArray()??Array.Empty<string>(),
                    ObserverSourceIds=offer.Cycles?.Where(x=>x.Outcome.PolicySource==IndependentObservationPolicy).Select(x=>x.Outcome.Id).ToArray()??Array.Empty<string>(),
                    SourceWeights=offer.Cycles?.Select(x=>x.Weight).ToArray()??Array.Empty<decimal>(),
                    LatestAvailableAt=offer.Cycles is {Length:>0}? (long?)offer.Cycles.Max(x=>x.Outcome.AvailableAt):null});
            if(jointResourceFrontier||name=="GREEDY_CORRECTED_MARGIN")
                admissions.Add(new{At=at,Id=id,Decision="BOUNDED_RESOURCE_RESERVATION",
                    ReservedMarginEurAtRequest=choice.Units*offer.UnitMargin,AggregatePendingMarginEur=PendingMargin()});
        }
        void AllocateJoint(long at,Offer[] offers)
        {
            if(jointResourceFrontier){AllocateResourceFrontier(at,offers);return;}
            while(true)
            {
                var available=offers.Where(o=>OpeningSymbolAvailable(o.Symbol)).ToArray();
                var now=ledger.Summary(at);
                var choices=available.Select(o=>JointChoice(o,now,at)).OfType<JointAllocation>()
                    .OrderByDescending(x=>x.LowerLog).ThenByDescending(x=>x.LowerMeanEur)
                    .ThenBy(x=>x.Offer.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Offer.H).ThenBy(x=>x.Offer.Side).ToArray();
                if(choices.Length==0)break;
                RequestAllocation(at,choices[0],"COMPARE_BOTH_DIRECTIONS_HORIZONS_AND_ACTUAL_LEGAL_VOLUMES");
                // Reservations are now real Pending. Recompute every remaining
                // opportunity against that same continuous common book.
            }
        }
        public static void VerifyJointChoiceAndConfirmedRelease()
        {
            VerifyJointChoiceAndConfirmedRelease(false);
            VerifyJointChoiceAndConfirmedRelease(true);
        }
        static void VerifyJointChoiceAndConfirmedRelease(bool nativeCycle)
        {
            string root=Path.Combine(Path.GetTempPath(),"mxm-joint-fixture-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);const long at=7*Day+Hour+15000;Book? book=null;
            string[] symbols={"S","T","EURUSD"};
            try
            {
                Write(Path.Combine(root,"manifest.json"),new Manifest(Study,Day,10*Day,101*Day,new string('a',64),
                    new string('b',64),"h1.json",new string('c',64),symbols,
                    Policy:nativeCycle?"DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1":"COMPLETE_CYCLE_JOINT_CAPITAL_V2",
                    ExecutableManagementCompetition:nativeCycle,DirectionalHeldAuthority:nativeCycle,
                    NativeCompleteCycleLearning:nativeCycle));
                Write(Path.Combine(root,"terms.json"),symbols.Select(symbol=>
                {
                    var c=new NativeObservedContractTerms(symbol,"USD",100*Day,1,1,100,1,4,0,1,0,"USD",0,
                        0,-1m,2m,2,24,0,3,false,0);
                    return new Captured(symbol,Day,100*Day,new Terms(c,new[]{new Margin(1,1,1)},true,0,false,0,2,2,new string('d',64),"FIXTURE"));
                }).ToArray());
                Write(Path.Combine(root,"frozen.json"),Array.Empty<Frozen>());
                Write(Path.Combine(root,"h1.json"),new Input(Array.Empty<NativeSourceSeries>()));
                Write(Path.Combine(root,"cycle-bank.json"),Array.Empty<NativeCompleteCycleOutcome>());
                Write(Path.Combine(root,"coverage.json"),symbols.SelectMany(symbol=>new[]{"BID","ASK"}.Select(side=>
                    new Coverage(symbol,side,Day,new[]{new long[]{Day,10*Day-1}}))).ToArray());
                var env=new EnvironmentData(root,true,"UNCONDITIONAL");
                void Touch(long clock)
                {
                    foreach(string symbol in symbols)
                    {
                        env.Points[symbol][0].At=env.Points[symbol][1].At=clock;
                        env.Points[symbol][0].Value=symbol=="EURUSD"?1.10m:100m;
                        env.Points[symbol][1].Value=symbol=="EURUSD"?1.11m:100.01m;
                    }
                    env.InvalidateQuoteCaches();
                }
                Touch(at);book=new Book(nativeCycle?"ADAPTIVE_NATIVE":"JOINT_PRIOR",env,root,root);book.Event(at,"MARK");
                Offer Proposal(string symbol,int side,decimal target,decimal stop)=>new(symbol,1,at,at+Hour,side,
                    100,1,target-100,stop,side>0?target:target+.01m,side>0?4m:5m,1,1,24,6,6*Day,
                    Enumerable.Range(0,24).Select(i=>new MonetaryScenario(target,1m/24,(i/4+1),Day+i,6*Day,1)).ToArray(),
                    ForecastOrigin:at);
                var longer=Proposal("S",1,105m,99.5m);var shorter=Proposal("S",-1,94.5m,101m);
                var s=book.ledger.Summary(at);var l=book.JointChoice(longer,s,at);var r=book.JointChoice(shorter,s,at);
                Check(l is not null&&r is not null&&l.LowerLog>r.LowerLog&&shorter.NetPerUnit>longer.NetPerUnit,
                    "FULL_LEGAL_VOLUME_CAN_REVERSE_MINIMUM_UNIT_DIRECTION_RANK");
                book.RequestAllocation(at,l!,"FIXTURE_JOINT_SELECTION");
                Check(book.ledger.PositionSnapshot().Length==0&&book.pending.Count==1,"ALLOCATION_REQUEST_IS_NOT_FILL");
                Check(!book.OpeningSymbolAvailable("S")&&book.OpeningSymbolAvailable("T"),"PENDING_SYMBOL_NOT_A_REPLACEMENT");
                Touch(at+2);book.Tick(at+2);
                var p=book.ledger.PositionSnapshot().Single();var alternate=Proposal("T",1,104m,99.5m);
                Check(!book.OpeningSymbolAvailable("S")&&book.OpeningSymbolAvailable("T"),"HELD_SYMBOL_NOT_A_REPLACEMENT");
                book.Close(at+3,p,p.Units,"ECONOMIC_CONTINUATION",competitor:alternate);book.reallocations[p.Id]=alternate;
                Check(book.ledger.PositionSnapshot().Single().Units==p.Units&&!book.pending.Values.Any(x=>x.Source.Symbol=="T"),
                    "MANAGEMENT_CANNOT_SPEND_REQUESTED_RELEASE");
                book.MonthlyRestore(at+3);Touch(at+5);book.Tick(at+5);
                Check(book.ledger.PositionSnapshot().Length==0&&book.pending.Values.Single().Source.Symbol=="T"&&
                    book.ownCycles.Count==1&&book.ownCycles[0].NetEur<0,
                    "CONFIRMED_CLOSE_REVALIDATES_ALTERNATIVE_AND_LEARNS_COMPLETE_LOSS");
                Touch(at+7);book.Tick(at+7);
                Check(book.ledger.PositionSnapshot().Single().Symbol=="T"&&book.pending.Count==0,
                    "REALLOCATED_OPEN_REQUIRES_ITS_OWN_LATER_FILL_REVALIDATION");
                var signed=book.ownCycles[0] with{SignedFinancingEur=-.25m,NetEur=book.ownCycles[0].NetEur-.25m};
                var funded=NativeCausalMonetaryCalibration.SelectCompleteCycles(new[]{signed},signed.Symbol,signed.Side,
                    signed.Horizon,at+8,at+8,NativeResearchMonetaryScenario.Domain,1,1);
                Check(funded.Length==1&&funded[0].Outcome.SignedFinancingEur==-.25m,
                    "CONSUMER_COMPLETE_CYCLE_SIGNED_DEBIT_IS_NOT_POSITIVE_COST_COLUMN");
                var tHeld=book.ledger.PositionSnapshot().Single();
                var capture=env.TermsBy["S"];
                env.TermsBy["S"]=capture with{Terms=capture.Terms with{Contract=capture.Terms.Contract with{MaximumUnits=1m}}};
                long comparisonAt=at+7;
                var current=env.Quote("T",comparisonAt)!;
                var retainedOffer=Proposal("T",1,current.Bid+.1m/tHeld.Units,99.5m)
                    with{At=comparisonAt,End=comparisonAt+Hour};
                var availableOffer=Proposal("S",1,104m,99.5m)
                    with{At=comparisonAt,End=comparisonAt+Hour};
                var holdValue=book.RemainingForUnits(retainedOffer,current,tHeld,tHeld.Units,comparisonAt);
                var availableChoice=book.JointChoice(availableOffer,book.ledger.Summary(comparisonAt),comparisonAt);
                Check(holdValue is >0m&&availableChoice is not null&&availableChoice.Units==1m&&
                    availableChoice.LowerMeanEur>holdValue.Value,"OLD_PROXY_WOULD_PREFER_UNNECESSARY_FULL_RELEASE");
                book.ManageJointCapital(comparisonAt,tHeld,retainedOffer,new[]{availableOffer},current);
                Check(book.pending.Count==0&&book.ledger.PositionSnapshot().Single()==tHeld,
                    "ALREADY_FINANCEABLE_REPLACEMENT_DOES_NOT_CAUSE_CLOSE_OR_REDUCE");
                if(nativeCycle)
                {
                    Check(!env.JointPolicy&&book.CycleLearningEnabled&&book.ownCycles.Count==1,
                        "NATIVE_POLICY_ACTUAL_COMPLETE_CYCLE_FEEDBACK_WITHOUT_JOINT_POLICY_SWITCH");
                    var observed=book.ownCycles[0];
                    var query=availableOffer with{ForecastOrigin=comparisonAt};
                    NativeCompleteCycleOutcome Row(int i,decimal gross)
                    {
                        long origin=(1+i/5)*Day+(i%5+1)*Hour;
                        return observed with{Id="fixture-reference-"+i,OriginAt=origin,OpenedAt=origin+1,
                            ClosedAt=origin+2,AvailableAt=origin+2,InitialRiskEur=1m,GrossEur=gross,
                            SpreadEur=0m,SlippageEur=0m,CommissionsEur=0m,ConversionEur=0m,
                            SignedFinancingEur=0m,NetEur=gross,CurrentPolicy=false};
                    }
                    env.ReferenceCycles=Enumerable.Range(0,25).Select(i=>Row(i,-2m)).Append(
                        Row(25,999m) with{AvailableAt=comparisonAt}).ToArray();
                    var issued=book.WithCompleteCycles(query,comparisonAt);
                    Check(issued.Cycles is {} sample&&sample.Any(x=>x.Outcome.Id==observed.Id)&&
                        sample.All(x=>x.Outcome.AvailableAt<comparisonAt&&x.Outcome.OriginAt<comparisonAt),
                        "NATIVE_CYCLE_OWN_FEEDBACK_CONSUMED_AND_EQUAL_CLOCK_EXCLUDED");
                    Check(book.JointChoice(query,book.ledger.Summary(comparisonAt),comparisonAt) is null&&
                        book.RobustUnits(issued,book.ledger.Summary(comparisonAt))==0,
                        "NATIVE_MATURE_LOSS_CHANGES_ACTUAL_COMPETITOR_AND_PRIMARY_VOLUME");
                    env.ReferenceCycles=Enumerable.Range(0,25).Select(i=>Row(i,20m)).ToArray();
                    var positive=book.WithCompleteCycles(query,comparisonAt);
                    var chosen=book.JointChoice(query,book.ledger.Summary(comparisonAt),comparisonAt);
                    Check(chosen is not null&&positive.Cycles is {Length:>0}&&
                        book.RobustUnits(positive,book.ledger.Summary(comparisonAt))>0,
                        "NATIVE_MATURE_GAIN_REACHES_LEGAL_VOLUME");
                    book.RequestAllocation(comparisonAt,chosen!,"FIXTURE_NATIVE_CYCLE_CONSUMPTION");
                    Check(book.pending.Values.Single().Source.Cycles is {Length:>0},
                        "NATIVE_ISSUED_CYCLE_SAMPLE_BOUND_TO_PENDING");
                    book.MonthlyRestore(comparisonAt);
                    Touch(comparisonAt+2);book.Tick(comparisonAt+2);
                    Check(book.ledger.PositionSnapshot().Any(x=>x.Symbol=="S")&&
                        book.held.Values.Any(x=>x.Source.Symbol=="S"&&x.Source.Cycles is {Length:>0}),
                        "NATIVE_COMPLETE_CYCLE_ACTUAL_FILL_REVALIDATION");
                    Console.WriteLine("NATIVE_COMPLETE_CYCLE_RECORD_MATURITY_VOLUME_COMPETITION_AND_FILL_PASS");
                }
                // The quote is deliberately stale when the forecast expires.
                // Release only the untransmitted intent, with no synthetic fill
                // or fabricated broker acknowledgement, and preserve the funded ledger.
                var expiry=new Book("EXPIRY_FIXTURE",env,root,root);
                try
                {
                    long start=comparisonAt+10,end=start+Hour;
                    Touch(start);
                    expiry.Event(start,"MARK");
                    var proposal=longer with{At=start,End=end,ForecastOrigin=start};
                    string id="EXPIRY_FIXTURE-P1";
                    expiry.Event(start,"REQUEST_OPEN",id,proposal.Symbol,proposal.Side,1m,
                        reason:"NATIVE_CONDITIONAL_SELECTION");
                    expiry.pending[id]=new(id,proposal,start,1m,false,"NATIVE_CONDITIONAL_SELECTION");
                    expiry.ExpireOpeningAuthority(end-1);
                    Check(expiry.pending.Count==1&&expiry.ReservedRisk()>0m,"UNFILLED_AUTHORITY_RETAINED_BEFORE_END");
                    expiry.Tick(end);
                    Check(expiry.pending.Count==0&&expiry.ReservedRisk()==0m&&
                        expiry.ledger.Summary().CashEur==300m&&expiry.ledger.Summary().CompleteRoundTrips==0&&
                        expiry.ledger.Summary().OpenPositions==0&&expiry.ledger.Summary().PendingIntents==0&&
                        expiry.rejects.GetValueOrDefault("OPEN_FORECAST_AUTHORITY_EXPIRED")==1,
                        "EXPIRED_UNFILLED_AUTHORITY_RELEASES_ONLY_LOCAL_RESERVATION_WITHOUT_QUOTE");
                    expiry.Tick(end+1);
                    Check(expiry.rejects.GetValueOrDefault("OPEN_FORECAST_AUTHORITY_EXPIRED")==1,
                        "EXPIRED_OPEN_INTENT_CANNOT_FILL_OR_EXPIRE_TWICE");
                }
                finally{expiry.money.Dispose();expiry.management.Dispose();expiry.admissions.Dispose();expiry.facts.Dispose();}
                Console.WriteLine("JOINT_DIRECTION_LEGAL_VOLUME_CONFIRMED_RELEASE_REVALIDATION_RESTORE_AND_COMPLETE_LOSS_LEARNING_PASS");
            }
            finally
            {
                if(book is not null){book.money.Dispose();book.management.Dispose();book.admissions.Dispose();book.facts.Dispose();}
                Directory.Delete(root,true);
            }
        }
        public void SaveCompleteCycleFeedback()
        {
            Write(Path.Combine(output,name+"-complete-cycle-feedback.json"),ownCycles);
            WriteShards(output,name+"-complete-cycle-support",completeCycleSupport.Values);
        }
        bool RememberCompleteCycle(LedgerPosition position,long at,Held? recoveredHeld=null,long? availableAt=null)
        {
            if(!env.JointPolicy&&!env.M.NativeCompleteCycleLearning)return false;
            var h=recoveredHeld??held[position.Id];
            if(env.M.ReconcileFundingCharges&&(!ledger.PositionFundingChargeAuthorityKnown(position.Id)||
                fundingGaps.Values.Any(x=>x.PositionId==position.Id)))
            {deferredFundingCycles[position.Id]=new(position,h,at);return false;}
            if(ownCycles.Any(x=>x.Id==position.Id))return true;
            var fragments=ledger.ClosedFragments(position.Id);
            var reconciled=env.M.ReconcileFundingCharges?ledger.ReconciledFragments(position.Id,availableAt??at):null;
            if(h.InitialRiskEur is not decimal initialRisk||initialRisk<=0m||h.InitialUnits is not decimal initialUnits||initialUnits<=0m||h.InitialOrigin is not long origin||
                h.OpenedAt is not long opened||fragments.Count(x=>x.CompletesRoundTrip)!=1||
                fundingGaps.Values.Any(x=>x.PositionId==position.Id))return false;
            decimal units=fragments.Sum(x=>x.Units);if(units!=initialUnits)return false;
            string evidence=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                new{position.Id,Fragments=fragments,Reconciled=reconciled,h.InitialRiskEur,h.InitialUnits,Origin=origin},J)))).ToLowerInvariant();
            if(fragments.Any(x=>x.SpreadEur is null||x.SlippageEur is null||x.ConversionEur is null))return false;
            var r=new NativeCompleteCycleOutcome(position.Id,position.Symbol,position.Side,h.Source.H,origin,opened,at,availableAt??at,
                units,initialRisk,fragments.Sum(x=>x.GrossEur),fragments.Sum(x=>x.SpreadEur!.Value),
                fragments.Sum(x=>x.SlippageEur!.Value),fragments.Sum(x=>x.CommissionsEur),fragments.Sum(x=>x.ConversionEur!.Value),
                -fragments.Sum(x=>x.FinancingEur)+(reconciled?.Sum(x=>x.SignedLateFundingEur)??0m),
                reconciled?.Sum(x=>x.NetEur)??fragments.Sum(x=>x.NetEur),NativeResearchMonetaryScenario.Domain,IsIndependentObservation?IndependentObservationPolicy:name,evidence,true,!IsIndependentObservation);
            ownCycles.Add(r);return true;
        }
        decimal? RemainingForUnits(Offer next,LedgerQuote q,LedgerPosition position,decimal units,long at)
        {
            if(units==0)return 0m;
            return ContinuationForUnits(next,q,position,units,at)?.LowerMeanEur;
        }
        NativeEconomicUtility? ContinuationForUnits(Offer next,LedgerQuote q,LedgerPosition position,decimal units,long at)
        {
            // Symmetric policy: the same entry geometry on the joint and the
            // single-position path (MAI-3 B3). Legacy: unchanged path-mode stop.
            if(DecisionSymmetric&&held.TryGetValue(position.Id,out var entry))next=ContinuationGeometry(entry,position,next);
            else if(env.PathMode>0&&held.TryGetValue(position.Id,out var prior))
            {
                decimal stop=position.Side>0?Math.Max(prior.Source.Stop,next.Stop):Math.Min(prior.Source.Stop,next.Stop);
                next=next with{Stop=stop,ReserveStop=null};
            }
            var residual=env.PathMode>0?position with{Units=units,EntryFeeRemaining=position.EntryFeeRemaining*units/position.Units,
                EntryConversionRemaining=position.EntryConversionRemaining*units/position.Units,FinancingRemaining=position.FinancingRemaining*units/position.Units}:position with{Units=units};
            var d=env.MonetaryDistribution(next,q,units,at,residual);if(d is null)return null;
            var s=ledger.Summary(at);if(s.LiquidationEquityEur is not decimal equity)return null;
            lastJointTailScenarios=(d.Value.Nets,d.Value.Weights);
            return NativeRobustEconomicUtility.Evaluate(d.Value.Nets,d.Value.Weights,d.Value.Days,equity,true);
        }
        void ManageJointCapital(long at,LedgerPosition p,Offer? next,Offer[] offers,LedgerQuote q)
        {
            var now=ledger.Summary(at);
            lastJointTailScenarios=null;
            var continuation=next is null?null:ContinuationForUnits(next,q,p,p.Units,at);
            var tailOperands=SymmetricTailOperands(at,lastJointTailScenarios);
            decimal? hold=continuation?.LowerMeanEur;
            bool economicClose=continuation is {} cu&&NativeContinuationDecision.EconomicCloseRequired(cu,DecisionSymmetric,
                tailOperands.Tail,tailOperands.Budget,DecisionSymmetric,tailOperands.Material);
            RecordContinuationDiagnostic(at,p,next,next is not null&&DecisionSymmetric&&held.TryGetValue(p.Id,out var geometryHeld)?
                ContinuationGeometry(geometryHeld,p,next):next,q,continuation,"JOINT_CAPITAL",continuation is null?
                "CLOSE_REMAINING_DISTRIBUTION_OR_FINANCING_UNAVAILABLE":economicClose?"CLOSE_ECONOMIC_CONTINUATION":"HOLD_OR_COMPARE_RELEASE",null);
            if(continuation is null){Close(at,p,p.Units,"REMAINING_DISTRIBUTION_OR_FINANCING_UNAVAILABLE");return;}
            if(economicClose){Close(at,p,p.Units,"ECONOMIC_CONTINUATION",next);return;}
            if(now.LiquidationEquityEur is not decimal equity||now.FreeMarginEur is not decimal free)return;
            var c=env.TermsBy[p.Symbol].Terms.Contract;var h=held[p.Id];
            var releases=new HashSet<decimal>{p.Units};
            for(int j=0;j<=6;j++)
            {
                decimal raw=p.Units/(1<<j);
                if(raw>=c.MinimumUnits)releases.Add(c.MinimumUnits+Math.Floor((raw-c.MinimumUnits)/c.VolumeStepUnits)*c.VolumeStepUnits);
            }
            // A replacement is not a benefit of release if the same portfolio can
            // finance it while retaining the position. Compare against HOLD plus
            // the best already-financeable alternative on this same book clock.
            // This is a conditional one-competitor proxy, not a correlation bound.
            if(!FundingAllowsOpen)return;
            var alternatives=offers.Where(o=>o.Symbol!=p.Symbol&&OpeningSymbolAvailable(o.Symbol)).ToArray();
            decimal withoutRelease=alternatives.Select(o=>JointChoice(o,now,at)?.LowerMeanEur??0m).DefaultIfEmpty(0m).Max();
            // Legacy: hold lower bound. Symmetric: a release must strictly dominate
            // the hold UPPER bound (conservative alternative vs optimistic hold).
            decimal holdWithAvailableCapital=NativeContinuationDecision.HoldComparisonValueEur(continuation,DecisionSymmetric,
                tailOperands.Tail,tailOperands.Budget,DecisionSymmetric,tailOperands.Material)+Math.Max(0m,withoutRelease);
            decimal bestValue=holdWithAvailableCapital,bestRelease=0;JointAllocation? best=null;
            foreach(decimal release in releases.OrderBy(x=>x))
            {
                if(release<=0||release>p.Units)continue;decimal left=p.Units-release;
                try{NativeBrokerContractCosts.Validate(c,release);if(left>0)NativeBrokerContractCosts.Validate(c,left);}
                catch(ArgumentException){continue;}
                decimal? retained=RemainingForUnits(next!,q,p,left,at);if(retained is null)continue;
                decimal extraFee=NativeFundedLedger.Fee(q,release,-p.Side)+(left>0?NativeFundedLedger.Fee(q,left,-p.Side):0m)
                    -NativeFundedLedger.Fee(q,p.Units,-p.Side);
                decimal afterEquity=equity-extraFee,afterFree=free+release*Math.Max(p.MarginPerUnit,q.MarginPerUnit)-extraFee;
                foreach(var alternative in alternatives)
                {
                    var choice=JointChoice(alternative,now,at,afterEquity,afterFree,release*h.Source.RiskPerUnit,true);
                    if(choice is null)continue;
                    decimal value=retained.Value+choice.LowerMeanEur-extraFee;
                    management.Add(new{At=at,p.Id,p.Symbol,Decision="JOINT_HOLD_REDUCE_CLOSE_COMPARISON",ReleaseUnits=release,
                        RetainedUnits=left,HoldLowerEur=hold,AlreadyFinanceableAlternativeLowerEur=withoutRelease,
                        HoldWithAvailableCapitalLowerEur=holdWithAvailableCapital,RetainedLowerEur=retained,ExtraSplitFeeEur=extraFee,
                        Alternative=PublicOffer(choice.Offer),AlternativeUnits=choice.Units,AlternativeLowerEur=choice.LowerMeanEur,
                        CombinedConditionalValueEur=value,HypotheticalEquityEur=afterEquity,CapitalReleasedAtRequest=0m,
                        CommonCorrelationBoundCertified=false});
                    if(value>bestValue){bestValue=value;bestRelease=release;best=choice;}
                }
            }
            if(best is not null)
            {
                Close(at,p,bestRelease,bestRelease==p.Units?"ECONOMIC_CONTINUATION":"ALTERNATIVE_CAPITAL_PRODUCTIVITY",next,best.Offer);
                if(pending.TryGetValue(p.Id,out var instruction)&&NativeProtectiveIntentPriority.IsLocalEconomic(instruction.Reason))
                    reallocations[p.Id]=best.Offer;
            }
        }
        void RevalidateReleasedOpportunity(string positionId,string filledReason,long at)
        {
            if(!reallocations.Remove(positionId,out var original))return;
            if(!NativeProtectiveIntentPriority.IsLocalEconomic(filledReason)||!FundingAllowsOpen||
                !OpeningSymbolAvailable(original.Symbol))
            {management.Add(new{At=at,PositionId=positionId,Decision="REALLOCATION_REFUSED_AFTER_CLOSE_FILL",Reason=filledReason});return;}
            var choice=JointChoice(original,ledger.Summary(at),at);
            if(choice is null){management.Add(new{At=at,PositionId=positionId,Decision="ALTERNATIVE_REVALIDATION_FAILED_AFTER_CONFIRMED_FILL"});return;}
            RequestAllocation(at,choice,"ALTERNATIVE_REVALIDATED_ONLY_AFTER_CONFIRMED_CLOSE_FILL");
        }
    }
    static int EvaluateJointCycles(string work,string output)
    {
        Directory.CreateDirectory(output);
        var all=new EnvironmentData(work,true,"UNCONDITIONAL");
        var matched=new EnvironmentData(work,true,"MATCHED_PRIOR");
        var context=new EnvironmentData(work,true,"MATCHED_CONTEXT");
        Check(all.JointPolicy&&all.M.Resume is null&&all.M.From==1727740800000&&all.M.Until==1733011200000,"JOINT_NEW_PROTOCOL_SCOPE");
        var envs=new[]{all,matched,context};
        var books=new[]{new Book("MIN_PROXY_PRIOR",all,work,output),new Book("JOINT_PRIOR",all,work,output),
            new Book("JOINT_MATCHED_PRIOR",matched,work,output),new Book("JOINT_CONTEXT",context,work,output),
            new Book("JOINT_CYCLE",all,work,output),new Book("JOINT_CYCLE_MANAGEMENT",all,work,output)};
        var clockSet=Enumerable.Range(0,(int)((all.M.Until-all.M.From)/60000)).Select(i=>all.M.From+i*60000L)
            .Concat(all.Forecasts.Values.Where(x=>x.At>=all.M.From&&x.At<all.M.Until).Select(x=>x.At)).ToHashSet();
        foreach(var c in all.TermsBy.Values.Select(x=>x.Terms.Contract))
        {
            long cursor=all.M.From-1;
            while(NativeBrokerContractCosts.NextScheduledSwapCharge(c,cursor) is long next&&next<all.M.Until)
            {Check(next>cursor,"JOINT_FUNDING_SCHEDULER_PROGRESS");clockSet.Add(next);cursor=next;}
        }
        var clocks=clockSet.OrderBy(x=>x).ToArray();int clock=0;long groups=0;bool complete=false;
        void Clock(long at)
        {
            foreach(var b in books)b.Clock(at);
            var date=DateTimeOffset.FromUnixTimeMilliseconds(at);
            if(at>all.M.From&&date.Day==1&&at%Day==0)
            {foreach(var e in envs)e.VerifyFundingFixingRestore();foreach(var b in books)b.MonthlyRestore(at);}
        }
        using var raw=File.OpenRead(Path.Combine(work,all.M.Ticks));
        using var stream=new GZipStream(raw,CompressionMode.Decompress,true);using var reader=new BinaryReader(stream);
        Tick? tick=Next(reader);
        try
        {
            while(tick is not null)
            {
                long at=tick.At;
                while(clock<clocks.Length&&clocks[clock]<at){Clock(clocks[clock]);clock++;}
                do{foreach(var e in envs)e.Update(tick);tick=Next(reader);}while(tick is not null&&tick.At==at);
                if(clock<clocks.Length&&clocks[clock]==at){Clock(at);clock++;}
                foreach(var b in books)b.Tick(at);groups++;
            }
            while(clock<clocks.Length){Clock(clocks[clock]);clock++;}
            foreach(var b in books)b.FinalizeNative(all.M.Until-1);
            var result=books.Select(b=>b.Finish(all.M.Until-1)).ToArray();
            foreach(var b in books)b.SaveCompleteCycleFeedback();
            Write(Path.Combine(output,"summary.json"),new{Study="OWNER_COMPLETE_CYCLE_JOINT_CAPITAL_1",all.M.From,all.M.Until,
                Books=result,RawTimestampGroups=groups,ReferenceCompleteCycles=all.ReferenceCycles.Length,
                SourceBrokerRequests=0,Orders=0,OriginalModelsRefitted=0,CapitalResets=0,InitialCapitalEurPerAlternative=300,
                AlternativeProfitsSummed=false,AnnualQualification=false,HistoricalBrokerAuthorityCertified=false,
                ContinuousDrawdownCertified=false,IndependentConfirmation=false,CloudActivated=false,
                Optimization="GREEDY_FULL_LEGAL_VOLUME_UTILITY_RECOMPUTED_AFTER_EACH_RESERVATION_NOT_GLOBAL_OPTIMUM",
                MultipleSelectionInferenceCertified=false});
            complete=true;return 0;
        }
        finally
        {
            foreach(var b in books)b.PreservePartial(complete);
            string root=Path.Combine(work,"protected");Directory.CreateDirectory(root);
            all.SaveFundingFixings(root,"UNCONDITIONAL");matched.SaveFundingFixings(root,"MATCHED_PRIOR");
            context.SaveFundingFixings(root,"MATCHED_CONTEXT");
        }
    }
}
