using Mxm.Core;
using System.IO.Compression;
using System.Text.Json;
internal static partial class Program
{
    const int AnnualFrontierWidth=32;
    static bool JointResourceFits(decimal free,decimal pendingMargin,decimal globalRisk,decimal prefixMargin,decimal prefixRisk,decimal margin,decimal risk)
        =>margin>0m&&risk>0m&&PendingMarginFits(free,pendingMargin+prefixMargin+margin)&&prefixRisk+risk<=globalRisk;
    sealed record FrontierFixture(string Symbol,decimal Net,decimal Margin,decimal Risk);
    static void VerifyAnnualJointFrontier()
    {
        var items=new[]{new FrontierFixture("A",6m,180m,20m),new FrontierFixture("A",4m,85m,10m),
            new FrontierFixture("B",5m,100m,12m),new FrontierFixture("C",4m,100m,12m)};
        bool Fits(FrontierFixture item,IReadOnlyList<FrontierFixture> prefix)=>JointResourceFits(300m,0m,30m,
            prefix.Sum(x=>x.Margin),prefix.Sum(x=>x.Risk),item.Margin,item.Risk);
        var choice=NativeResourceFrontier.Search(items,x=>x.Symbol,x=>x.Net,x=>x.Margin,x=>x.Risk,Fits,AnnualFrontierWidth);
        Check(choice.Items.Length==2&&choice.ValueEur==9m&&choice.MarginEur<210m&&choice.RiskProxyEur<=30m,
            "ANNUAL_FRONTIER_COMBINATION_CAN_DOMINATE_SINGLE");
        Check(!JointResourceFits(300m,100m,30m,0m,0m,110m,10m)&&
            JointResourceFits(300m,100m,30m,0m,0m,109m,10m)&&
            !JointResourceFits(300m,0m,20m,90m,15m,90m,6m),"ANNUAL_FRONTIER_RETAINS_AGGREGATE_GATES");
        int[] roster={0,1,2};
        int[] resource={10,5,5};decimal[] returns={6,4,4};
        bool FitsIndex(int i,IReadOnlyList<int> p)=>p.Sum(j=>resource[j])+resource[i]<=10;
        var marginal=NativeResourceFrontier.SearchJoint(roster,i=>i.ToString(),FitsIndex,
            p=>p.Sum(i=>returns[i]),32);
        Check(marginal.ObjectiveComplete&&marginal.WitnessValue==8m&&marginal.Marginals[0].ExactDifference==-2m,
            "JOINT_MARGINAL_DISPLACEMENT");
        decimal[][] opposite={new[]{-3m,5m},new[]{5m,-3m}};
        decimal Worst(IReadOnlyList<int> p)=>Enumerable.Range(0,2).Min(k=>p.Sum(i=>opposite[i][k]));
        var complement=NativeResourceFrontier.SearchJoint(new[]{0,1},i=>i.ToString(),(i,p)=>true,p=>Worst(p),16);
        Check(complement.ObjectiveComplete&&complement.WitnessValue==2m,"JOINT_MARGINAL_COMPLEMENT");
        opposite[1]=new[]{-3m,5m};
        var correlated=NativeResourceFrontier.SearchJoint(new[]{0,1},i=>i.ToString(),(i,p)=>true,p=>Worst(p),16);
        Check(correlated.WitnessValue==0m,"JOINT_MARGINAL_CORRELATION");
        decimal[][] substitute={new[]{-3m,5m},new[]{-3m,5m},new[]{5m,-3m}};
        var ties=NativeResourceFrontier.SearchJoint(roster,i=>i==2?"C":"AB",(i,p)=>true,
            p=>Enumerable.Range(0,2).Min(k=>p.Sum(i=>substitute[i][k])),16);
        Check(ties.ObjectiveComplete&&ties.WitnessValue==2m&&ties.Marginals[0].ExactDifference==0m&&
            ties.Marginals[1].ExactDifference==0m&&ties.Marginals[2].ExactDifference==2m,"JOINT_MARGINAL_SUBSTITUTION");
        var truncated=NativeResourceFrontier.SearchJoint(roster,i=>i.ToString(),FitsIndex,p=>p.Sum(i=>returns[i]),1);
        Check(!truncated.EnumerationComplete&&truncated.Marginals.All(x=>x.ExactDifference is null),
            "JOINT_MARGINAL_NO_FALSE_CERTIFICATE");
        var unknown=NativeResourceFrontier.SearchJoint(roster,i=>i.ToString(),FitsIndex,
            p=>p.Contains(0)?(decimal?)null:p.Sum(i=>returns[i]),32);
        Check(unknown.EnumerationComplete&&!unknown.ObjectiveComplete&&unknown.Marginals[0].WithFeasibleWitness&&
            unknown.Marginals[0].WithWitness is null,"JOINT_MARGINAL_UNKNOWN_NOT_ZERO");
        Check(NativeResourceFrontier.JointDifferenceBounds(5,9,6,8)==(-3m,3m),"JOINT_MARGINAL_VALID_BOUNDS");
        var ten=Enumerable.Range(0,10).ToArray();
        var ordered=NativeResourceFrontier.SearchJoint(ten,i=>i.ToString(),(i,p)=>p.Count<2,p=>(decimal)p.Count,128);
        var canonical=NativeResourceFrontier.SearchJoint(ten,i=>i.ToString(),(i,p)=>p.Count<2,p=>(decimal)p.Count,128,permutationInvariant:true);
        Check(ordered.Visited==101&&ordered.DistinctVisited==56&&canonical.Visited==56&&
            canonical.Generated==56&&canonical.ObjectiveComplete&&canonical.WitnessValue==ordered.WitnessValue,
            "JOINT_CANONICAL_ONLY_SYMMETRIC");
        var dual=NativeResourceFrontier.SearchJoint(roster,i=>i.ToString(),FitsIndex,p=>p.Sum(i=>returns[i]),32,
            permutationInvariant:true,witnessAllowed:p=>!p.Contains(0));
        Check(dual.ObjectiveComplete&&dual.IneligibleValues==1&&dual.Marginals[0].WithFeasibleWitness&&
            dual.Marginals[0].WithWitness is null&&dual.WitnessValue==8m,"JOINT_KNOWN_EXCLUDED_NOT_UNKNOWN");
        var limited=NativeResourceFrontier.SearchJoint(ten,i=>i.ToString(),(i,p)=>true,p=>(decimal)p.Count,4,permutationInvariant:true);
        Check(limited.Visited==4&&limited.PeakQueued<=4&&limited.BudgetOmitted>0&&!limited.ObjectiveComplete,
            "JOINT_QUEUE_MEMORY_BOUND");
    }
    sealed partial class Book
    {
        void AllocateResourceFrontier(long at,Offer[] offers)
        {
            while(true)
            {
                var now=ledger.Summary(at);
                if(now.LiquidationEquityEur is not decimal equity||now.FreeMarginEur is not decimal free||
                    RiskPeak(now) is not decimal peak||!FundingAllowsOpen)return;
                decimal pm=PendingMargin(),global=.299m*peak-(peak-equity)-ReservedRisk();
                var roster=new List<JointAllocation>();
                var shadowRoster=PairedMarginalStudy?new List<JointAllocation>():null;
                var greedy=offers.Where(o=>OpeningSymbolAvailable(o.Symbol))
                    .Select(o=>JointChoice(o,now,at,feasibleVolumes:roster,shadowVolumes:shadowRoster)).OfType<JointAllocation>()
                    .OrderByDescending(x=>x.LowerLog).ThenByDescending(x=>x.LowerMeanEur)
                    .ThenBy(x=>x.Offer.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Offer.H).ThenBy(x=>x.Offer.Side).ToArray();
                // Existing native frontier, exact admitted-volume alternatives,
                // same common-book margin and risk. Lower NET is conditional
                // additive value, not a simultaneous calibrated probability.
                decimal Margin(JointAllocation x)=>x.Units*x.Offer.UnitMargin;
                bool Fits(JointAllocation item,IReadOnlyList<JointAllocation> prefix)=>
                    JointResourceFits(free,pm,global,prefix.Sum(Margin),prefix.Sum(x=>x.RiskEur),Margin(item),item.RiskEur);
                if(shadowRoster is not null)
                {
                    // Same-state shadow partitions only. Mixed horizon/domain
                    // trajectories cannot yet share the terminal payoff authority.
                    foreach(var part in shadowRoster.GroupBy(x=>(x.Offer.H,CompleteCycle:x.Offer.Cycles is not null)))
                    {
                        var items=part.ToArray();
                        if(items.Select(x=>x.Offer.Symbol).Distinct(StringComparer.Ordinal).Take(2).Count()<2)continue;
                        admissions.Add(new{At=at,Decision="SHADOW_JOINT_MARGINAL_FRONTIER",
                            part.Key.H,part.Key.CompleteCycle,LegalRoster=items.Length,
                            Result=ShadowCommonFrontier(items,Fits,equity),ActualSelectionChanged=false,
                            IndividualEconomicRefusalsIncluded=true,MixedHorizonTerminalAuthority=false});
                    }
                }
                if(greedy.Length==0)return;
                var chosen=NativeResourceFrontier.Search(roster,x=>x.Offer.Symbol,x=>x.LowerMeanEur,Margin,x=>x.RiskEur,Fits,AnnualFrontierWidth,
                    capitalHours:PairedMarginalStudy&&roster.All(x=>x.MarginHours is >0m)?x=>x.MarginHours!.Value:null);
                // No change when there is no competing combination. Retain
                // the incumbent's exact lower-log selection in singletons.
                bool use=chosen.Items.Length>=2&&chosen.ValueEur>greedy[0].LowerMeanEur&&
                    chosen.Items.Sum(x=>x.LowerLog)>=greedy[0].LowerLog;
                if(PairedMarginalStudy&&chosen.Items.Length>=2)
                {
                    var paired=PairedCommonPortfolio(chosen.Items,greedy[0],equity);
                    bool priorUse=use;
                    use=paired?.Comparison is {Positive:true,CandidatePositiveAgainstWait:true};
                    admissions.Add(new{At=at,Decision="PAIRED_COMMON_FRONTIER_OBJECTIVE",PriorAdditiveUse=priorUse,ActualUse=use,
                        Comparison=paired?.Comparison is {} c?new{c.Origins,c.Days,c.MeanNet,c.LowerNet,c.LowerLogDifference,
                            c.CandidateDownside,c.ComparatorDownside,c.CandidatePositiveAgainstWait}:null,
                        ProposedMarginHours=paired?.ProposedMarginHours,ComparatorMarginHours=paired?.ComparatorMarginHours,
                        CommonOriginHorizonRequired=true,ActualJointTailCertified=false,OpportunityCostCertified=false});
                }
                if(roster.Select(x=>x.Offer.Symbol).Distinct(StringComparer.Ordinal).Take(2).Count()==2)
                {
                    var certificate=NativeResourceFrontier.Certify(roster,x=>x.Offer.Symbol,x=>x.LowerMeanEur,Fits,chosen,128);
                    admissions.Add(new{At=at,Decision="JOINT_RESOURCE_FRONTIER_BOUNDED_CERTIFICATE",Alternatives=roster.Count,
                        ActualFrontierSelected=use,certificate.Common,certificate.Exclusions,certificate.OracleStateBudget,
                        certificate.ActualSearchSelectionUnchanged,SampledVolumeGridOnly=true,
                        ConditionalAdditiveValueOnly=true,JointTailValueCertified=false});
                }
                if(!use)
                {
                    RequestAllocation(at,greedy[0],"COMPARE_BOTH_DIRECTIONS_HORIZONS_AND_ACTUAL_LEGAL_VOLUMES");
                    continue;
                }
                admissions.Add(new{At=at,Decision="JOINT_RESOURCE_FRONTIER_PREVIEW",Alternatives=roster.Count,
                    GreedySymbol=greedy[0].Offer.Symbol,GreedyUnits=greedy[0].Units,GreedyLowerNetEur=greedy[0].LowerMeanEur,
                    FrontierLowerNetEur=chosen.ValueEur,chosen.MarginEur,chosen.RiskProxyEur,chosen.ExploredStates,
                    FreeMarginEur=free,OtherPendingMarginEur=pm,GlobalRiskBudgetEur=global,
                    Selected=chosen.Items.Select(x=>new{x.Offer.Symbol,x.Offer.H,x.Offer.Side,x.Units,x.LowerMeanEur,x.LowerLog,x.RiskEur,MarginEur=Margin(x),
                        AlternativeWithoutSymbolEur=chosen.AlternativeWithoutSymbolEur[x.Offer.Symbol]}).ToArray(),
                    ConditionalAdditiveValueOnly=true,JointTailValueCertified=false,CapitalReleasedAtRequest=0m});
                int issued=0;
                foreach(var item in chosen.Items)
                {
                    if(!FundingAllowsOpen||!OpeningSymbolAvailable(item.Offer.Symbol))break;
                    // Reprice and recheck the selected legal volume, NOT a
                    // stale estimate or a different greedy volume. Any loss
                    // of authority breaks this prefix and triggers recompute.
                    var exact=JointChoice(item.Offer,ledger.Summary(at),at,exactUnits:item.Units);
                    if(exact is null||exact.Units!=item.Units)break;
                    RequestAllocation(at,exact,"NATIVE_RESOURCE_FRONTIER_EXACT_VOLUME_REVALIDATED");
                    issued++;
                }
                if(issued==0)
                {
                    // Recheck the incumbent rather than spin or assume
                    // unrealized capital from the rejected alternatives.
                    var fallback=JointChoice(greedy[0].Offer,ledger.Summary(at),at,exactUnits:greedy[0].Units);
                    if(fallback is null)return;
                    RequestAllocation(at,fallback,"RESOURCE_FRONTIER_REVALIDATION_FALLBACK");
                }
            }
        }
        public object BoundedCapitalResult(long at)
        {
            var s=ledger.Summary(at);var fragments=ledger.ClosedFragments();
            var requests=facts.Where(x=>x.Kind=="REQUEST_OPEN").ToArray();
            var ends=facts.Where(x=>x.Kind is "OPEN_FILL" or "MODEL_OPEN_INTENT_EXPIRED").ToDictionary(x=>x.PositionId);
            var reservations=admissions.Select(x=>JsonSerializer.SerializeToElement(x,J))
                .Where(x=>x.TryGetProperty("Decision",out var d)&&d.GetString()=="BOUNDED_RESOURCE_RESERVATION")
                .ToDictionary(x=>x.GetProperty("Id").GetString()!,x=>x.GetProperty("ReservedMarginEurAtRequest").GetDecimal());
            Check(reservations.Count==requests.Length&&requests.All(x=>reservations.ContainsKey(x.PositionId)),"ANNUAL_FRONTIER_EXACT_RESERVATION_ROSTER");
            long End(LedgerEvent x)=>ends.TryGetValue(x.PositionId,out var e)?e.At:at;
            Check(requests.All(x=>End(x)>=x.At&&reservations[x.PositionId]>0m),"ANNUAL_FRONTIER_RESERVATION_INTERVAL");
            decimal pendingMs=requests.Sum(x=>(decimal)(End(x)-x.At));
            decimal reservationHours=requests.Sum(x=>reservations[x.PositionId]*(End(x)-x.At))/3600000m;
            return new{Name=name,ModelCashEur=s.CashEur,ModelLiquidationEquityEur=s.LiquidationEquityEur,
                ClosedNetEur=s.ClosedNetEur,CompleteEpisodes=s.CompleteRoundTrips,s.OpenPositions,s.PendingIntents,s.MaximumSampledDrawdown,
                UnknownEquityClocks=unknownEquity,UnknownFundingClocks=unknownFunding,ObservedDrawdownGuardViolations=observedGuardViolations,
                Requests=requests.Length,Fills=ends.Values.Count(x=>x.Kind=="OPEN_FILL"),Expired=ends.Values.Count(x=>x.Kind=="MODEL_OPEN_INTENT_EXPIRED"),
                ObservedPendingIntentDurationMs=pendingMs,ObservedReservedMarginEurHours=reservationHours,
                CensoredPendingRequests=requests.Count(x=>!ends.ContainsKey(x.PositionId)),
                ReservationAmountIsActualModelRequestOperand=true,BrokerMarginTimeCertified=false,
                FrontierPreviews=admissions.Count(x=>JsonSerializer.SerializeToElement(x,J).TryGetProperty("Decision",out var d)&&d.GetString()=="JOINT_RESOURCE_FRONTIER_PREVIEW"),
                QualifiedPortfolioNetEur=(decimal?)null,Rejects=rejects};
        }
    }
    // Same native economic books, same quotes, frozen origin and maturity
    // inputs. Only the opening-allocation rule differs. No earlier portfolio
    // replay: before the registered start only market/funding state warms.
    static int EvaluateAnnualCapitalFrontier(string root,string output,bool marginalStudy=false,bool observerStudy=false,bool contextStudy=false,bool integratedStudy=false,bool pathStudy=false)
    {
        string work=Path.Combine(root,"model-input");var m=Read<Manifest>(Path.Combine(work,"manifest.json"));
        Check(!(marginalStudy&&observerStudy)&&(!contextStudy||observerStudy)&&(!integratedStudy||contextStudy)&&(!pathStudy||contextStudy&&!integratedStudy),"DISTINCT_STUDY_SCOPE");
        long from=observerStudy?1734825600000L:marginalStudy?1729468800000L:1728864000000L,
            until=observerStudy?1735430400000L:marginalStudy?1730073600000L:1729468800000L;
        Check(m.From==1727740800000L&&m.Until==until&&m.SegmentFrom==from&&m.NativeAnnualJointOpening&&
            m.NativeCompleteCycleLearning&&m.AnnualContinuitySelection&&m.ReconcileFundingCharges&&m.Resume is null&&
            !m.IndependentCycleObservation&&!m.SeparateQuoteGapGeometry,"ANNUAL_FRONTIER_WINDOW_SCOPE");
        var forecasts=Read<Frozen[]>(Path.Combine(work,"observation-forecasts.json"));
        var origins=Read<NativeRealizationOrigin[]>(Path.Combine(work,"observation-origins.json"));
        var maturity=origins.Where(x=>x.AvailableAt.HasValue).ToDictionary(x=>(x.Symbol,x.At),x=>x.AvailableAt!.Value);
        var names=pathStudy?new[]{"MANAGED_CYCLE_CONTEXT_LOCAL","JOINT_PATH_FIXED","JOINT_PATH_SEARCH","JOINT_PATH_CYCLE_CALIBRATED"}:integratedStudy?new[]{"MANAGED_CYCLE_SPARSE_UNWEIGHTED","MANAGED_CYCLE_CONTEXT_DONOR"}:contextStudy?new[]{"MANAGED_CYCLE_CONTEXT_STRICT","MANAGED_CYCLE_CONTEXT_SPARSE"}:observerStudy?new[]{"OBSERVER_REFERENCE_COMMON","OBSERVER_ENRICHED_COMMON"}:marginalStudy?new[]{"SAMPLED_VOLUME_FRONTIER","EXPANDED_VOLUME_FRONTIER","PAIRED_MARGINAL_FRONTIER"}:
            new[]{"GREEDY_CORRECTED_MARGIN","JOINT_RESOURCE_FRONTIER"};
        var extra=observerStudy?Read<ObservationHorizonMaturity[]>(Path.Combine(work,"observation-h2-maturities.json")).ToDictionary(x=>(x.Symbol,x.H,x.At),x=>x.AvailableAt):null;
        Directory.CreateDirectory(output);
        var transferred=integratedStudy||pathStudy?TransferDonorForecasts(work,m,forecasts,maturity,extra,from,output,localOnly:pathStudy):forecasts;
        var envs=names.Select(n=>new EnvironmentData(work,n is "MANAGED_CYCLE_CONTEXT_DONOR" or "MANAGED_CYCLE_CONTEXT_LOCAL"?transferred:forecasts,maturity,extra)).ToArray();
        if(integratedStudy)envs[1].OriginalContextForecasts=forecasts.ToDictionary(x=>(x.Symbol,x.H,x.At,x.Target));
        if(pathStudy)
        {
            envs[0].OriginalContextForecasts=forecasts.ToDictionary(x=>(x.Symbol,x.H,x.At,x.Target));
            for(int i=1;i<envs.Length;i++)envs[i].EnableJointPath(work,i,i>1?envs[1]:null);
        }
        if(observerStudy)
        {
            var seed=Read<NativeCompleteCycleOutcome[]>(Path.Combine(work,"observer-seed.json"));
            Check(seed.Length==77&&seed.Select(x=>x.Id).Distinct().Count()==77&&seed.All(x=>x.MonetaryComplete&&!x.CurrentPolicy&&
                x.PolicySource==IndependentObservationPolicy&&x.BookDomain==NativeResearchMonetaryScenario.Domain&&x.AvailableAt<from),
                "COMMON_OBSERVER_STRICT_SEED");
            if(contextStudy)foreach(var e in envs)e.IndependentCycles.AddRange(seed);
            else envs[1].IndependentCycles.AddRange(seed);
        }
        Directory.CreateDirectory(output);
        var books=names.Select((n,i)=>new Book(n,envs[i],work,output,jointResourceFrontier:observerStudy||marginalStudy||i!=0)).ToArray();
        var grid=Enumerable.Range(0,(int)((until-m.From)/60000)).Select(i=>m.From+i*60000L)
            .Concat(Enumerable.Range(0,(int)((until-from)/Hour)).Select(i=>from+i*Hour+15000L)).ToHashSet();
        foreach(var c in envs[0].TermsBy.Values.Select(x=>x.Terms.Contract))
        {
            long cursor=m.From-1;
            while(NativeBrokerContractCosts.NextScheduledSwapCharge(c,cursor) is long charge&&charge<until)
            {Check(charge>cursor,"ANNUAL_FRONTIER_FUNDING_CLOCK_PROGRESS");grid.Add(charge);cursor=charge;}
        }
        var clocks=grid.OrderBy(x=>x).ToArray();int clock=0;long rows=0,warm=0;bool complete=false;
        void Clock(long at)
        {
            if(at<from){foreach(var e in envs)e.ObserveFundingAt(at);return;}
            foreach(var b in books)b.Clock(at);
        }
        using var raw=File.OpenRead(Path.Combine(work,m.Ticks));using var gzip=new GZipStream(raw,CompressionMode.Decompress);
        using var reader=new BinaryReader(gzip);Tick? next=Next(reader);
        try
        {
            while(next is not null&&next.At<until)
            {
                long at=next.At;
                while(clock<clocks.Length&&clocks[clock]<at)Clock(clocks[clock++]);
                do{foreach(var e in envs)e.Update(next);if(at<from)warm++;else rows++;next=Next(reader);}while(next is not null&&next.At==at);
                if(clock<clocks.Length&&clocks[clock]==at)Clock(clocks[clock++]);
                if(at>=from)foreach(var b in books)b.Tick(at);
            }
            while(clock<clocks.Length)Clock(clocks[clock++]);
            Check(rows>0&&warm>0,"ANNUAL_FRONTIER_AUTHENTIC_SOURCE");
            foreach(var b in books)b.FinalizeNative(until-1);
            var results=books.Select(b=>b.Finish(until-1)).ToArray();
            var capital=books.Select(b=>b.BoundedCapitalResult(until-1)).ToArray();
            var money=books.Select(b=>b.NativeComplementaryMoneySummary()).ToArray();
            if(integratedStudy)Write(Path.Combine(output,"cycle-context-bank-coverage.json"),books.Select(b=>b.CycleContextCoverage()).ToArray());
            Write(Path.Combine(output,"summary.json"),new{Study=pathStudy?"OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1":integratedStudy?"OWNER_INTEGRATED_DONOR_CYCLE_ATTRIBUTION_1":contextStudy?"OWNER_MANAGED_CYCLE_CONTEXT_1":observerStudy?"OWNER_ANNUAL_OBSERVER_COMMON_CAPITAL_1":marginalStudy?"OWNER_ANNUAL_MARGINAL_VOLUME_FRONTIER_1":"OWNER_ANNUAL_PENDING_RESOURCE_FRONTIER_1",From=from,Until=until,
                WarmupFrom=m.From,WarmupQuoteRows=warm,EvaluationQuoteRows=rows,InitialCapitalEurPerAlternative=300,CapitalResets=0,
                Books=results,Money=money,Capital=capital,AlternativeProfitsSummed=false,ExposedDevelopment=true,
                OriginalPoliciesReplayed=0,OriginalForecastsRefitted=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
                ContinuousDrawdownCertified=false,AnnualQualification=false,IndependentConfirmation=false});
            complete=true;return 0;
        }
        finally
        {
            foreach(var b in books)b.PreservePartial(complete);
            for(int i=0;i<envs.Length;i++)envs[i].SaveFundingFixings(Path.Combine(work,"protected"),names[i]);
        }
    }
}
