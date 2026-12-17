using Mxm.Core;
internal static partial class Program
{
    record MonetaryScenario(decimal ProjectedBid,decimal Weight,long Day,long Origin,long Mature,int CompatibleColumns)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public NativePathStep[]? Steps{get;init;}
    }
    record ResidualCell(NativePartialPriceState State,NativePartialPriceLabel Label,decimal Error);
    sealed partial class EnvironmentData
    {
        sealed class ResidualHistoryCache
        {
            public readonly Dictionary<(string,int,long),ResidualCell[]> Cells=new();
            public long Day=-1;
        }
        ResidualHistoryCache residualHistory=new();
        public bool RobustPolicy=>M.Policy is "DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1" or "COMPLETE_CYCLE_JOINT_CAPITAL_V2";
        public bool JointPolicy=>M.Policy=="COMPLETE_CYCLE_JOINT_CAPITAL_V2"||M.AnnualContinuitySelection;
        ResidualCell[] History(string symbol,int h,long at)
        {
            long cutoff=at/Day*Day;var key=(symbol,h,cutoff);
            // Daily histories are deterministic in the immutable issued forecast roster.
            // Evict old day slices; any earlier request recomputes identically.
            if(residualHistory.Day!=cutoff){residualHistory.Cells.Clear();residualHistory.Day=cutoff;}
            var residualCells=residualHistory.Cells;
            if(residualCells.TryGetValue(key,out var rows))return rows;
            rows=endpoints.GetValueOrDefault((symbol,h),Array.Empty<Frozen>()).Where(f=>f.At+h*Hour<cutoff&&
                (!NativeComplementaryEconomicStudy||TryNativeMaturity(f,out long witness)&&witness<cutoff))
                .Select(f=>
                {
                    var s=Panel.State(symbol,f.At-15000,f.At);
                    if(s is null)return null;
                    Check(f.Adaptive!.LatestTrainingAt<f.At&&f.LatestFeedbackAt<f.At,"ROBUST_PAST_FORECAST_CAUSALITY");
                    var label=Panel.Label(s,h,s.Origin+h*Hour);
                    if(NativeComplementaryEconomicStudy)
                    {Check(TryNativeMaturity(f,out long available),"ROBUST_MATURITY_IDENTITY");label=label with{AvailableAt=available};}
                    return label.Endpoint is decimal actual?new ResidualCell(s,label,actual-f.Adaptive!.Mean):null;
                }).OfType<ResidualCell>().OrderBy(x=>x.State.Origin).ToArray();
            Check(rows.Select(x=>x.State.Origin).Distinct().Count()==rows.Length,"ROBUST_DISTINCT_ORIGINS");
            residualCells[key]=rows;return rows;
        }
        public Offer? Build(string symbol,int h,long at,int? heldSide=null)
            =>RobustPolicy?BuildDistribution(symbol,h,at,heldSide):LegacyBuild(symbol,h,at,heldSide);
        public object InspectDiscoveryInputs(string symbol,int h,int side,long at)
        {
            bool terms=TermsBy.TryGetValue(symbol,out var c);
            bool quote=Quote(symbol,at) is not null;
            bool forecast=Forecasts.TryGetValue((symbol,h,at,"Endpoint"),out var f)&&f.Adaptive is not null;
            bool? causal=forecast?f!.Adaptive!.LatestTrainingAt<at&&f.LatestFeedbackAt<at:null;
            bool state=Panel.State(symbol,at-15000,at) is not null;
            bool? direction=forecast?!(NativeComplementaryEconomicStudy&&
                (M.AnnualContinuitySelection?f!.Adaptive!.Mean==0m:side!=Math.Sign(f!.Adaptive!.Mean))):null;
            bool? contract=terms?side>0||c!.Terms.ShortAllowed:null;
            var peer=NativeCausalMonetaryCalibration.EstimateCompleteCyclePeerInformation(
                ReferenceCycles.Concat(IndependentCycles),symbol,side,h,at,NativeResearchMonetaryScenario.Domain);
            return new{TermsKnown=terms,ExecutableQuoteKnown=quote,ForecastKnown=forecast,ForecastCausal=causal,
                StateKnown=state,DirectionPermitted=direction,ContractSidePermitted=contract,InsideWindow=at+h*Hour<M.Until,
                Peer=peer is null?null:new{peer.LocalOrigins,peer.LocalDays,peer.LocalSupport,peer.PeerOnly,peer.PeerRows,
                    peer.PeerClocks,peer.PeerDays,peer.PeerSymbols,peer.MaximumPeerRowShare,peer.MaximumEffectiveDonorWeight,
                    peer.EveryDonorRemovalRetainsSupport,peer.LatestAvailableAt,InformationGrossSign=Math.Sign(peer.InformationGrossPerRisk),
                    GrossSignChanged=peer.LocalGrossPerRisk is decimal local&&peer.CombinedGrossPerRisk is decimal combined?
                        (bool?)(Math.Sign(local)!=Math.Sign(combined)):null,
                    Donors=peer.Donors.Select(d=>new{d.Symbol,d.Rows,d.EffectiveWeight,d.RemainingClocks,d.RemainingDays,d.RemainingSupport}),
                    peer.HistoricalTaxonomyCertified,peer.ExecutableAuthority}};
        }
        Offer? BuildDistribution(string symbol,int h,long at,int? heldSide,int? openingSide=null,Action<string>? discovery=null)
        {
            Offer? NoOffer(string reason){discovery?.Invoke(reason);return null;}
            if(!TermsBy.TryGetValue(symbol,out var captured))return NoOffer("TERMS_MISSING");
            if(Quote(symbol,at) is not {} q)return NoOffer("QUOTE_UNKNOWN");
            if(!Forecasts.TryGetValue((symbol,h,at,"Endpoint"),out var f)||f.Adaptive is not {} model)
                return NoOffer("ENDPOINT_FORECAST_MISSING");
            if(model.LatestTrainingAt>=at||f.LatestFeedbackAt>=at)return NoOffer("FORECAST_NOT_CAUSAL");
            if(at+h*Hour>=M.Until)return NoOffer("WINDOW_BOUNDARY_CENSORED");
            if(Panel.State(symbol,at-15000,at) is not {} state)return NoOffer("INFORMATION_STATE_MISSING");
            var rows=History(symbol,h,at);
            if(PathMode>0)rows=rows.Where(r=>HistoricalPath(r,h) is not null).ToArray();
            int days=rows.Select(x=>x.Label.AvailableAt/Day).Distinct().Count();
            if(rows.Length<24||days<5)return NoOffer("ENDPOINT_HISTORY_SUPPORT");
            var scales=Enumerable.Range(0,9).Select(i=>
            {
                var values=rows.Select(x=>x.State.Features[i]).OfType<decimal>().ToArray();
                if(values.Length<2)return 0m;
                decimal mean=values.Average();return values.Average(x=>Math.Abs(x-mean));
            }).ToArray();
            var pathRows=rows.Where(x=>x.Label.Adverse.HasValue&&x.Label.Favorable.HasValue).ToArray();
            if(pathRows.Length<24||pathRows.Select(x=>x.Label.AvailableAt/Day).Distinct().Count()<5)return NoOffer("PATH_HISTORY_SUPPORT");
            var weighted=rows.Select(r=>
            {
                int count=0;decimal distance=0m;
                for(int i=0;i<9;i++)if(scales[i]>0&&state.Features[i] is decimal a&&r.State.Features[i] is decimal b)
                {distance+=Math.Abs(a-b)/scales[i];count++;}
                return new{Row=r,Affinity=count>0?1m/(1m+distance/count):0m,Columns=count,Day=r.Label.AvailableAt/Day};
            }).ToArray();
            bool matched=M.ContextMode is "MATCHED_PRIOR" or "MATCHED_CONTEXT";
            var used=weighted.Where(x=>!matched||x.Columns>0).ToArray();
            int usedDays=used.Select(x=>x.Day).Distinct().Count();
            if(used.Length<24||usedDays<5)return NoOffer("CONTEXT_HISTORY_SUPPORT");
            decimal Affinity(decimal value,int columns)=>M.ContextMode is "UNCONDITIONAL" or "MATCHED_PRIOR"?1m:
                M.ContextMode=="LEGACY"&&columns==0?1m:value;
            var byDay=used.GroupBy(x=>x.Day).ToDictionary(g=>g.Key,g=>g.Sum(x=>Affinity(x.Affinity,x.Columns)));
            var distribution=used.Select(x=>new MonetaryScenario(state.Anchor+state.Scale*(model.Mean+x.Row.Error),
                Affinity(x.Affinity,x.Columns)/byDay[x.Day]/usedDays,x.Day,x.Row.State.Origin,x.Row.Label.AvailableAt,x.Columns)
                {Steps=PathMode>0?HistoricalPath(x.Row,h):null}).ToArray();
            // An invalid lower tail invalidates this forecast; it is never
            // deleted to make the remaining distribution look favorable.
            if(distribution.Any(x=>x.ProjectedBid<=0))return NoOffer("INVALID_ENDPOINT_PRICE_DISTRIBUTION");
            decimal min=captured.Terms.Contract.MinimumUnits;
            Offer? best=null;
            string reason="OFFER_NOT_PRODUCED";
            foreach(int side in openingSide is int forced?new[]{forced}:heldSide is int fixedSide?new[]{fixedSide}:new[]{1,-1})
            {
                if(NativeComplementaryEconomicStudy&&heldSide is null&&
                    (M.AnnualContinuitySelection?PathMode<2&&model.Mean==0m:side!=Math.Sign(model.Mean)))
                {reason="FORECAST_DIRECTION_GATE";continue;}
                // A prohibited short is a contract refusal, not a preventive
                // funding refusal. Avoid evaluating a nonexistent candidate.
                if(side<0&&!captured.Terms.ShortAllowed){reason="CONTRACT_SHORT_PROHIBITED";continue;}
                if(M.AnnualContinuitySelection&&heldSide is null&&!ProspectiveChargeSupport(symbol,side,min,at))
                {reason="PROSPECTIVE_CHARGE_UNKNOWN";continue;}
                decimal? funding=ProjectedFinance(symbol,at,at+h*Hour,side,min,at,q);
                if(funding is null){reason="PROJECTED_FUNDING_UNKNOWN";continue;}
                var nets=distribution.Select(x=>
                {
                    var future=ProjectBid(q,x.ProjectedBid);
                    return NativeExecutableEconomics.EstimateNet(q,future,side,min,NativeExecutableEconomics.EntryPrice(q,side,0),
                        side>0?future.Bid:future.Ask,0)+funding.Value;
                }).ToArray();
                var utility=NativeRobustEconomicUtility.Evaluate(nets,distribution.Select(x=>x.Weight).ToArray(),
                    distribution.Select(x=>x.Day).ToArray(),300m,calendarDistances:JointPolicy);
                // Minimum-size fee floors cannot veto a larger volume that
                // is legal under the common-book risk/margin constraints.
                // The actual volume gate recomputes every scenario and cost.

                decimal targetBid=distribution.Sum(x=>x.ProjectedBid*x.Weight)/distribution.Sum(x=>x.Weight);
                decimal move=pathRows.GroupBy(x=>x.Label.AvailableAt/Day).Average(g=>g.Select(x=>(side>0?x.Label.Adverse:x.Label.Favorable)!.Value)
                    .OrderBy(x=>x).ElementAt((int)Math.Floor((g.Count()-1)*.9m)));
                decimal width=rows.GroupBy(x=>x.Label.AvailableAt/Day).Average(g=>g.Select(x=>Math.Abs(x.Error))
                    .OrderBy(x=>x).ElementAt((int)Math.Floor((g.Count()-1)*.9m)));
                var geometry=StopGeometry(symbol,side>0?q.Bid:q.Ask,side,state.Scale*(move+width));
                decimal stop=geometry.Trigger;
                decimal target=side>0?targetBid:targetBid+q.Ask-q.Bid;
                if(stop<=0||geometry.Reserve<=0||!JointPolicy&&heldSide is null&&side*(target-(side>0?q.Bid:q.Ask))<=0||
                    PathMode<2&&M.AnnualContinuitySelection&&heldSide is null&&side*(target-(side>0?q.Ask:q.Bid))<=0)
                {reason="STOP_OR_TARGET_GEOMETRY";continue;}
                decimal risk=-NativeExecutableEconomics.EstimateNet(q,q,side,min,NativeExecutableEconomics.EntryPrice(q,side,0),geometry.Reserve,0)-
                    Math.Min(0,funding.Value);
                if(risk<=0){reason="NONPOSITIVE_ENTRY_RISK";continue;}
                var offer=new Offer(symbol,h,at,at+h*Hour,side,state.Anchor,state.Scale,(targetBid-state.Anchor)/state.Scale,
                    stop,target,utility.LowerMeanEur/min,risk/min,q.MarginPerUnit,used.Length,usedDays,used.Max(x=>x.Row.Label.AvailableAt),distribution,ForecastOrigin:at){ReserveStop=M.SeparateQuoteGapGeometry?geometry.Reserve:null};
                if(PathMode>=2&&heldSide is null&&side*(offer.Target-NativeExecutableEconomics.EntryPrice(q,side,0))<=0)
                {
                    var alternatives=PathTargetCandidates(offer,q).Where(x=>x>0&&side*(x-NativeExecutableEconomics.EntryPrice(q,side,0))>0).ToArray();
                    if(alternatives.Length==0){reason="PATH_NO_FAVORABLE_GEOMETRY";continue;}
                    offer=offer with{Target=alternatives[0]};
                }
                if(best is null||offer.NetPerUnit>best.NetPerUnit)best=offer;
            }
            discovery?.Invoke(best is null?reason:"OFFER_AVAILABLE");
            return best;
        }
        public (decimal[] Nets,decimal[] Weights,long[] Days)? MonetaryDistribution(Offer offer,LedgerQuote q,decimal units,long at,
            LedgerPosition? position=null)
        {
            LastCycleOperands=null;LastPathOperands=null;
            if(at>=offer.End)return null;
            if(PathMode>0)return PathDistribution(offer,q,units,at,position);
            if(position is null&&offer.Cycles is {} cycles)return CompleteCycleDistribution(offer,q,units,at,cycles);
            if(offer.Distribution is not {} distribution)return null;
            decimal? funding=ProjectedFinance(offer.Symbol,at,offer.End,offer.Side,units,position?.EntryAt??at,q);
            if(funding is null)return null;
            decimal current=position is null?0:NativeExecutableEconomics.LiquidationIncremental(q,position.Side,units,position.EntryPrice!.Value);
            var net=distribution.Select(x=>
            {
                var future=ProjectBid(q,x.ProjectedBid);
                return position is null?NativeExecutableEconomics.EstimateNet(q,future,offer.Side,units,
                    NativeExecutableEconomics.EntryPrice(q,offer.Side,0),offer.Side>0?future.Bid:future.Ask,0)+funding.Value:
                    NativeExecutableEconomics.LiquidationIncremental(future,position.Side,units,position.EntryPrice!.Value)+funding.Value-current;
            }).ToArray();
            return(net,distribution.Select(x=>x.Weight).ToArray(),distribution.Select(x=>x.Day).ToArray());
        }
    }
    sealed partial class Book
    {
        bool ManagementEnabled=>env.NativeComplementaryEconomicStudy||name is "ECONOMIC_MANAGEMENT" or "ROBUST_GRAPH_MANAGEMENT" or "JOINT_CYCLE_MANAGEMENT";
        decimal RobustUnits(Offer offer,LedgerSummary summary)
        {
            if(summary.LiquidationEquityEur is not decimal equity||summary.FreeMarginEur is not decimal free||
                env.Quote(offer.Symbol,offer.At) is not {} q||RiskPeak(summary) is not decimal peak)return 0m;
            var c=env.TermsBy[offer.Symbol].Terms.Contract;
            decimal reserved=ReservedRisk(),pendingMargin=PendingMargin();
            decimal global=.299m*peak-(peak-equity)-reserved;
            decimal budget=Math.Min(equity*.10m,global),margin=PendingMarginHeadroom(free,pendingMargin);
            decimal raw=Math.Min(c.MaximumUnits,Math.Min(budget/offer.RiskPerUnit,margin/offer.UnitMargin));
            var candidates=new HashSet<decimal>();
            if(raw>=c.MinimumUnits)
            {
                decimal max=c.MinimumUnits+Math.Floor((raw-c.MinimumUnits)/c.VolumeStepUnits)*c.VolumeStepUnits;
                if(max*offer.UnitMargin>=margin)max-=c.VolumeStepUnits;
                 if(max>=c.MinimumUnits){candidates.Add(c.MinimumUnits);candidates.Add(max);}
                for(int j=1;j<=6;j++)
                {
                    decimal trial=max/(1<<j);
                    if(trial>=c.MinimumUnits)candidates.Add(c.MinimumUnits+Math.Floor((trial-c.MinimumUnits)/c.VolumeStepUnits)*c.VolumeStepUnits);
                }
            }
            decimal chosen=0;double best=0;
            foreach(decimal units in candidates.OrderBy(x=>x))
            {
                if(units*offer.UnitMargin>=margin)continue;
                 var pairedEndpoint=env.M.NativeCompleteCycleLearning&&offer.Cycles is not null?
                    env.MonetaryDistribution(offer with{Cycles=null},q,units,offer.At):null;
                var endpointUtility=pairedEndpoint is {} pe?
                    NativeRobustEconomicUtility.Evaluate(pe.Nets,pe.Weights,pe.Days,equity,calendarDistances:env.JointPolicy):null;
                var distribution=env.MonetaryDistribution(offer,q,units,offer.At);
                if(distribution is null)continue;
                var d=distribution.Value;var u=NativeRobustEconomicUtility.Evaluate(d.Nets,d.Weights,d.Days,equity,calendarDistances:env.JointPolicy);
                bool selected=u.LowerMeanEur>0&&double.IsFinite(u.LowerExpectedLog)&&u.LowerExpectedLog>best;
                admissions.Add(new{At=offer.At,offer.Symbol,offer.H,Decision="ROBUST_LEGAL_VOLUME_CANDIDATE",Units=units,
                    EquityEur=equity,summary.ObservedPeakEur,UnderwritingPeakEur=peak,GlobalHeadroomEur=global,ReservedRiskEur=reserved,PendingMarginEur=pendingMargin,
                    AvailableRiskEur=budget,AvailableMarginEur=margin,MinimumUnits=c.MinimumUnits,StepUnits=c.VolumeStepUnits,
                    ScenarioNetEur=d.Nets,ScenarioWeights=d.Weights,ScenarioDays=d.Days,
                    ScenarioOrigins=OfferOrigins(offer),
                    u.MeanEur,u.LowerMeanEur,u.DownsideEur,u.PositiveProbability,
                    ExpectedLog=double.IsFinite(u.ExpectedLog)?(double?)u.ExpectedLog:null,
                    LowerExpectedLog=double.IsFinite(u.LowerExpectedLog)?(double?)u.LowerExpectedLog:null,u.Days,u.Origins,SelectedAtThisStep=selected,
                    DistributionAuthority=offer.Cycles is null?"ENDPOINT_RESIDUAL":"MATURE_COMPLETE_CYCLE",
                    CompleteCycleOperands=env.LastCycleOperands,PairedEndpointLowerMeanEur=endpointUtility?.LowerMeanEur,
                    PairedEndpointFeasible=endpointUtility is null?(bool?)null:
                        endpointUtility.LowerMeanEur>0&&double.IsFinite(endpointUtility.LowerExpectedLog)&&endpointUtility.LowerExpectedLog>0});
                if(selected){best=u.LowerExpectedLog;chosen=units;}
            }
            if(candidates.Count==0)admissions.Add(new{At=offer.At,offer.Symbol,offer.H,Decision="ROBUST_NO_LEGAL_CONTRACT_VOLUME",
                CashEur=summary.CashEur,EquityEur=equity,summary.ObservedPeakEur,AvailableRiskEur=budget,AvailableMarginEur=margin,
                MinimumUnits=c.MinimumUnits,StepUnits=c.VolumeStepUnits,MinimumRiskEur=c.MinimumUnits*offer.RiskPerUnit,
                MinimumMarginEur=c.MinimumUnits*offer.UnitMargin,GlobalRiskInsufficient=c.MinimumUnits*offer.RiskPerUnit>global,
                IndividualRiskInsufficient=c.MinimumUnits*offer.RiskPerUnit>.10m*equity,MarginInsufficient=c.MinimumUnits*offer.UnitMargin>=margin});
            return chosen;
        }
        decimal? RobustRemaining(Offer offer,LedgerQuote q,LedgerPosition position,long at)
        {
            lastRobustContinuation=null;lastRobustTailScenarios=null;
            var d=env.MonetaryDistribution(offer,q,position.Units,at,position);
            if(d is null)return null;
            var s=ledger.Summary(at);
            if(s.LiquidationEquityEur is not decimal equity)return null;
            var u=NativeRobustEconomicUtility.Evaluate(d.Value.Nets,d.Value.Weights,d.Value.Days,equity,calendarDistances:env.JointPolicy);
            lastRobustContinuation=u;lastRobustTailScenarios=(d.Value.Nets,d.Value.Weights);
            management.Add(new{At=at,position.Id,position.Symbol,Decision="REMAINING_DISTRIBUTION_OPERANDS",
                SunkEntryFeeEur=position.EntryFeeRemaining,BookedFinancingEur=position.FinancingRemaining,
                ScenarioIncrementalNetEur=d.Value.Nets,ScenarioWeights=d.Value.Weights,ScenarioDays=d.Value.Days,
                HorizonHours=offer.H,ScenarioOrigins=OfferOrigins(offer,remaining:true),
                u.MeanEur,u.LowerMeanEur,u.DownsideEur,u.PositiveProbability,u.Days,u.Origins,
                CurrentLiquidationIncrementalEur=NativeExecutableEconomics.LiquidationIncremental(q,position.Side,position.Units,position.EntryPrice!.Value),
                CapitalReleasedAtRequest=0m});
            return u.LowerMeanEur;
        }
    }
}
