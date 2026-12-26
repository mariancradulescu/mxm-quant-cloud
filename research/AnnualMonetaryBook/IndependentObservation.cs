using Mxm.Core;
using System.IO.Compression;
internal static partial class Program
{
    const string IndependentObservationPolicy="ANNUAL_INDEPENDENT_EXECUTABLE_OBSERVER";
    static void VerifyClassifiedGapGeometry()
    {
        var g=new NativeQuoteGapEnvelope().Observe(100m,101m,1000,2000,Age,true)
            .Observe(101m,121m,2000,100000,Age,true).Observe(121m,124m,100000,101000,Age,false);
        Check(g.FreshCoveredMaximum==1m&&g.DiscontinuousMaximum==20m&&g.AllObservedMaximum==20m,"GAP_CLASSIFICATION");
        Check(g.Geometry(124m,1,2m)==(120m,82m)&&g.Geometry(124m,-1,2m)==(128m,166m),"GAP_TRIGGER_RESERVE_BOTH_SIDES");
        g=g.Observe(124m,149m,101000,102000,Age,true);
        Check(g.AllObservedMaximum==25m&&g.FreshCoveredMaximum==25m&&g.Geometry(149m,1,2m)==(97m,97m),"FRESH_EXTREME_NOT_DISCARDED");
        var unknown=new NativeQuoteGapEnvelope().Observe(100m,120m,1000,100000,Age,false);
        Check(unknown.Geometry(120m,1,2m)==(78m,78m),"GAP_NO_FRESH_SUPPORT_FALLBACK");
    }
    record ObservationHorizonMaturity(string Symbol,int H,long At,long AvailableAt);
    record ObservationEqTarget(long At,string Symbol,int H,int Side,int Rank,long TerminalAt,int UnknownEquityClocks,int MatureOrigins,int MatureDays,System.Text.Json.JsonElement ExpectedLifecycle);
    sealed partial class Book
    {
        readonly List<object> observationEqWitnesses=new();
        void RecordObserverUnknownEquity(long at,string trigger)
        {
            if(!IsIndependentObservation||!(env.M.HorizonAwareObservation||env.M.ObservationEqWitnessReadback))return;
            observationEqWitnesses.Add(new{At=at,Trigger=trigger,Authority=ledger.PositionSnapshot().Select(p=>
                new{p.Symbol,p.Side,Direct=env.DiagnoseQuote(p.Symbol,at).Direct.Causes,
                    Composite=env.DiagnoseQuote(p.Symbol,at).Causes,
                    BidAt=env.Points[p.Symbol][0].At,AskAt=env.Points[p.Symbol][1].At}).ToArray()});
        }
        public object[] ObserverEqWitnesses()=>observationEqWitnesses.ToArray();
        public object ObservationReconstructedPath()=>new{
            Requests=facts.Where(x=>x.Kind=="REQUEST_OPEN").ToArray(),
            Fills=facts.Where(x=>x.Kind=="OPEN_FILL").ToArray(),
            Closures=ledger.ClosedFragments().ToArray()};
        public bool ObservationTerminalParity(ObservationEqTarget target)
        {
            var requests=facts.Where(x=>x.Kind=="REQUEST_OPEN").ToArray();
            var fills=facts.Where(x=>x.Kind=="OPEN_FILL").ToArray();
            if(requests.Length!=1||fills.Length!=1)return false;
            var req=requests[0];var fill=fills[0];
            return req.At==target.At&&req.Symbol==target.Symbol&&req.Side==target.Side&&
                fill.Symbol==req.Symbol&&fill.Side==req.Side&&fill.PositionId==req.PositionId&&fill.Units==req.Units&&
                req.Units==env.TermsBy[target.Symbol].Terms.Contract.MinimumUnits&&fill.At>=req.At&&fill.At<=target.TerminalAt&&
                unknownEquity==target.UnknownEquityClocks&&ledger.Summary().CompleteRoundTrips==1&&!ObservationActive&&
                observationEqWitnesses.Count==target.UnknownEquityClocks&&
                System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(target.ExpectedLifecycle.GetRawText()),
                    System.Text.Json.JsonSerializer.SerializeToNode(ObservationLifecycle(),J));
        }
        public bool ObservationActive=>pending.Count!=0||held.Count!=0;
        public bool BeginIndependentObservation(Offer offer,long at)=>BeginIndependentObservation(offer,at,out _);
        public bool BeginIndependentObservation(Offer offer,long at,out string refusal)
        {
            refusal="ISSUED";
            Check(IsIndependentObservation&&offer.Symbol==independentObservationSymbol&&!ObservationActive&&ownCycles.Count==0,
                "INDEPENDENT_ONE_EPISODE");
            // Prediction merit is not an observational sampling gate. ALL
            // executable and monetary constraints remain, even for this isolated book.
            if(!FundingAllowsOpen){refusal="FUNDING_AUTHORITY";return false;}
            if(env.Quote(offer.Symbol,at) is not {} q){refusal="EXECUTABLE_QUOTE_UNKNOWN";return false;}
            if(at>=offer.End){refusal="FORECAST_AUTHORITY_EXPIRED";return false;}
            var summary=ledger.Summary(at);
            if(summary.LiquidationEquityEur is not decimal equity||summary.FreeMarginEur is not decimal free||
                RiskPeak(summary) is not decimal peak||summary.MaximumSampledDrawdown>=.30m)
            {refusal="CURRENT_RISK_OR_CAPITAL_UNKNOWN";return false;}
            var c=env.TermsBy[offer.Symbol].Terms.Contract;decimal units=c.MinimumUnits;
            if(units<=0||units>c.MaximumUnits||q.MarginPerUnit<=0){refusal="CONTRACT_GRID_OR_MARGIN_UNKNOWN";return false;}
            if(env.CompleteEntryRisk(offer,q,units,at) is not decimal risk||risk<=0){refusal="MONETARY_RESERVE_UNKNOWN";return false;}
            if(risk>equity*.10m){refusal="INDIVIDUAL_RISK_MINIMUM_VOLUME";return false;}
            if(peak-equity+risk>=.299m*peak){refusal="GLOBAL_RISK_MINIMUM_VOLUME";return false;}
            if(!PendingMarginFits(free,units*q.MarginPerUnit)){refusal="MARGIN_MINIMUM_VOLUME";return false;}
            if(!env.ProspectiveChargeSupport(offer.Symbol,offer.Side,units,at)){refusal="PROSPECTIVE_CHARGE_UNKNOWN";return false;}
            if(NativeExecutableEconomics.TradeStopReached(offer.Side,offer.Side>0?q.Bid:q.Ask,offer.Stop)){refusal="STOP_REACHED";return false;}
            if(offer.Side*(offer.Target-NativeExecutableEconomics.EntryPrice(q,offer.Side,0))<=0){refusal="TARGET_GEOMETRY";return false;}
            if(env.MonetaryDistribution(offer,q,units,at) is null){refusal="MONETARY_DISTRIBUTION_UNKNOWN";return false;}
            string id=name+"-P"+(++sequence);
            offer=offer with{RiskPerUnit=risk/units,UnitMargin=q.MarginPerUnit};
            Event(at,"REQUEST_OPEN",id,offer.Symbol,offer.Side,units,reason:"NATIVE_CONDITIONAL_SELECTION");
            TrackContinuousConsumption(at,id,offer,"REQUEST");
            pending[id]=new(id,offer,at,units,false,"NATIVE_CONDITIONAL_SELECTION");
            return true;
        }
        public NativeCompleteCycleOutcome? CompletedObservation()
        {
            Check(IsIndependentObservation&&!ObservationActive,"INDEPENDENT_TERMINAL_SCOPE");
            if(ledger.Summary().HistoryEvidenceIncomplete||ledger.Summary().MaximumSampledDrawdown>=.30m||unknownEquity!=0||unknownFunding!=0||observedGuardViolations!=0||fundingGaps.Count!=0||
                deferredFundingCycles.Count!=0||ownCycles.Count!=1)return null;
            var row=ownCycles[0];
            if(row.CurrentPolicy||row.PolicySource!=IndependentObservationPolicy||
                !env.CoveredObservation(row.Symbol,row.OpenedAt,row.ClosedAt))return null;
            return row;
        }
        public object ProbeObservationConsumption(Offer offer,long at)
        {
            var selected=WithCompleteCycles(offer,at);
            var used=selected.Cycles??Array.Empty<NativeCompleteCycleSample>();
            var observed=used.Where(x=>x.Outcome.PolicySource==IndependentObservationPolicy).ToArray();
            var q=env.Quote(offer.Symbol,at);
            var projected=q is null?null:env.MonetaryDistribution(selected,q,env.TermsBy[offer.Symbol].Terms.Contract.MinimumUnits,at);
            return new{At=at,offer.Symbol,offer.H,offer.Side,Selected=used.Length,Observed=observed.Length,
                Repriced=projected is not null,ObservedRepriced=projected is not null&&observed.Length>0,
                LatestAvailable=observed.Length>0?(long?)observed.Max(x=>x.Outcome.AvailableAt):null};
        }
        public object ObservationLifecycle()
        {
            var s=ledger.Summary();
            return new{Requests=facts.Count(x=>x.Kind=="REQUEST_OPEN"),Fills=facts.Count(x=>x.Kind=="OPEN_FILL"),
                Expiries=facts.Count(x=>x.Kind=="MODEL_OPEN_INTENT_EXPIRED"),CompleteEpisodes=s.CompleteRoundTrips,
                s.OpenPositions,s.PendingIntents,UnknownEquityClocks=unknownEquity,UnknownFundingClocks=unknownFunding,
                GuardViolations=observedGuardViolations,UnresolvedFundingWindows=fundingGaps.Count,Rejects=rejects};
        }
        public void DisposeObservationJournals(){money.Dispose();management.Dispose();admissions.Dispose();facts.Dispose();}
    }
    // A bounded scheduled replay of a new observational policy, not a replay
    // of the old annual book. Both quotes and economic lifecycle use the same
    // consumer; no observer cash or positions can enter the portfolio.
    static int EvaluateIndependentObservation(string root,string output)
    {
        string work=Path.Combine(root,"model-input");var m=Read<Manifest>(Path.Combine(work,"manifest.json"));
        Check(m.IndependentCycleObservation&&m.SeparateQuoteGapGeometry&&m.AnnualContinuitySelection&&
            m.NativeCompleteCycleLearning&&m.ReconcileFundingCharges&&m.Resume is null,"INDEPENDENT_MANIFEST_SCOPE");
        Check(!(m.HorizonAwareObservation&&m.ObservationEqWitnessReadback)&&
            (!(m.HorizonAwareObservation||m.ObservationEqWitnessReadback)||m.AvailabilityAwareObservation),"OBSERVER_EXTENSION_SCOPE");
        long from=m.HorizonAwareObservation?1734220800000L:m.AvailabilityAwareObservation?1733616000000L:1733011200000L,
            until=m.HorizonAwareObservation?1734825600000L:m.AvailabilityAwareObservation?1734220800000L:1733616000000L;
        Check(m.From==1727740800000L&&m.Until==until&&(!m.AvailabilityAwareObservation||m.ObservationStart==from),"INDEPENDENT_BOUNDED_WINDOW");
        var forecasts=Read<Frozen[]>(Path.Combine(work,"observation-forecasts.json"));
        var receipts=Read<NativeRealizationOrigin[]>(Path.Combine(work,"observation-origins.json"));
        var maturity=receipts.Where(x=>x.AvailableAt.HasValue).ToDictionary(x=>(x.Symbol,x.At),x=>x.AvailableAt!.Value);
        var extra=m.HorizonAwareObservation?Read<ObservationHorizonMaturity[]>(Path.Combine(work,"observation-h2-maturities.json")):Array.Empty<ObservationHorizonMaturity>();
        Check(extra.All(x=>x.H==2&&x.AvailableAt>=x.At-15000+2*Hour&&x.AvailableAt<until),"H2_MATURITY_CLOCK");
        var env=new EnvironmentData(work,forecasts,maturity,m.HorizonAwareObservation?extra.ToDictionary(x=>(x.Symbol,x.H,x.At),x=>x.AvailableAt):null);
        var targets=m.ObservationEqWitnessReadback?Read<ObservationEqTarget[]>(Path.Combine(work,"observer-eq-targets.json")):Array.Empty<ObservationEqTarget>();
        Check(!m.ObservationEqWitnessReadback||targets.Length==14&&targets.Sum(x=>x.UnknownEquityClocks)==16&&
            targets.All(x=>x.At>=from&&x.TerminalAt<until&&x.At<x.TerminalAt&&x.UnknownEquityClocks>0&&x.Rank>0&&x.H==1&&Math.Abs(x.Side)==1)&&
            targets.Zip(targets.Skip(1),(x,y)=>x.TerminalAt<y.At).All(x=>x),"OBSERVER_EQ_EXACT_TARGET_SCOPE");
        var targetByAt=targets.ToDictionary(x=>x.At);ObservationEqTarget? activeTarget=null;
        var eqReadbacks=new List<object>();var eqParity=new HashSet<long>();
        var seed=m.AvailabilityAwareObservation?Read<NativeCompleteCycleOutcome[]>(Path.Combine(work,"observer-seed.json")):Array.Empty<NativeCompleteCycleOutcome>();
        Check(seed.Length==(m.HorizonAwareObservation||m.ObservationEqWitnessReadback?19:m.AvailabilityAwareObservation?2:0)&&seed.All(x=>x.MonetaryComplete&&!x.CurrentPolicy&&
            x.PolicySource==IndependentObservationPolicy&&x.AvailableAt<(m.ObservationEqWitnessReadback?until:from))&&seed.Select(x=>x.Id).Distinct().Count()==seed.Length&&
            (!m.ObservationEqWitnessReadback||seed.Count(x=>x.AvailableAt<from)==2),
            "INDEPENDENT_PRIOR_MATURE_SEED");
        env.IndependentCycles.AddRange(seed.Where(x=>x.AvailableAt<from));
        var futureSeeds=new Queue<NativeCompleteCycleOutcome>(seed.Where(x=>x.AvailableAt>=from).OrderBy(x=>x.AvailableAt));
        void ReleaseSeeds(long at){while(futureSeeds.TryPeek(out var s)&&s.AvailableAt<at)env.IndependentCycles.Add(futureSeeds.Dequeue());}
        Directory.CreateDirectory(output);
        using var probe=new ObservationProbe(new Book("INDEPENDENT_CONSUMER",env,work,output));
        var probes=new List<object>();var terminal=new List<object>();Book? active=null;long attempted=0,issued=0;
        long rows=0,clockOrdinal=0,candidateAttempts=0,availableClocks=0,activeAtClock=0;int cursor=0;
        var decisions=new List<object>();var attemptedByGroup=new Dictionary<(string,int,int),int>();
        var reasons=new Dictionary<string,int>();
        var discovery=new Dictionary<(string Symbol,int H,int Side,string Reason),long>();
        var discoveryIdentities=new HashSet<(long At,string Symbol,int H,int Side)>();
        var discoveryClocks=new HashSet<long>();
        var discoveryRows=new List<object>();
        void Count(string reason)=>reasons[reason]=reasons.GetValueOrDefault(reason)+1;
        var grid=Enumerable.Range(0,(int)((until-m.From)/60000)).Select(i=>m.From+i*60000L)
            .Concat(Enumerable.Range(0,(int)((until-from)/Hour)).Select(i=>from+i*Hour+15000L)).ToHashSet();
        foreach(var c in env.TermsBy.Values.Select(x=>x.Terms.Contract))
        {
            long last=m.From-1;
            while(NativeBrokerContractCosts.NextScheduledSwapCharge(c,last) is long charge&&charge<until)
            {Check(charge>last,"INDEPENDENT_FUNDING_CLOCK_PROGRESS");grid.Add(charge);last=charge;}
        }
        var clocks=grid.OrderBy(x=>x).ToArray();
        void Complete(long at)
        {
            if(active is null||active.ObservationActive)return;
            var row=active.CompletedObservation();
            if(m.ObservationEqWitnessReadback)
            {
                Check(activeTarget is not null,"EQ_READBACK_ACTIVE_ID");
                var target=activeTarget!;
                bool parity=at==target.TerminalAt&&row is null&&active.ObservationTerminalParity(target);
                if(parity)Check(eqParity.Add(target.At),"EQ_DUPLICATE_PARITY_IDENTITY");
                eqReadbacks.Add(new{target.At,target.Symbol,target.H,target.Side,target.Rank,ExpectedTerminal=target.TerminalAt,ActualTerminal=at,
                    ExpectedUnknown=target.UnknownEquityClocks,TerminalParity=parity,OriginalPathFullyComparable=false,
                    OriginalIndividualFillPriceComparable=false,OriginalIndividualEqClockComparable=false,
                    NewlyQualified=false,Lifecycle=active.ObservationLifecycle(),Witnesses=active.ObserverEqWitnesses()});
                Write(Path.Combine(work,"eq-path-"+target.At+".json"),active.ObservationReconstructedPath());
                active.DisposeObservationJournals();active=null;activeTarget=null;return;
            }
            if(row is not null)
            {
                Check(row.AvailableAt<=at&&!env.IndependentCycles.Any(x=>x.Id==row.Id),"INDEPENDENT_RELEASE_IDENTITY");
                env.IndependentCycles.Add(row);
            }
            if(m.AvailabilityAwareObservation)terminal.Add(m.HorizonAwareObservation?(object)new{At=at,Matured=row is not null,Lifecycle=active.ObservationLifecycle(),EqWitnesses=active.ObserverEqWitnesses()}:new{At=at,Matured=row is not null,Lifecycle=active.ObservationLifecycle()});
            else terminal.Add(new{At=at,Matured=row is not null});
            active.DisposeObservationJournals();active=null;
        }
        void Clock(long at)
        {
            env.ObserveFundingAt(at);ReleaseSeeds(at);
            if(active is not null){active.Clock(at);Complete(at);}
            if(at<from||at%Hour!=15000)return;
            if(m.ObservationEqWitnessReadback)
            {
                if(!targetByAt.TryGetValue(at,out var target))return;
                Check(active is null,"EQ_READBACK_OVERLAPPING_TARGET");
                var fixedOffer=env.BuildAll(target.Symbol,target.H,at).SingleOrDefault(x=>x.Side==target.Side);
                Check(fixedOffer is not null,"EQ_READBACK_ORIGINAL_OFFER_UNAVAILABLE");
                var originalSupport=NativeCausalMonetaryCalibration.SelectCompleteCycles(env.ReferenceCycles.Concat(env.IndependentCycles),
                    target.Symbol,target.Side,target.H,fixedOffer!.ForecastOrigin>0?fixedOffer.ForecastOrigin:fixedOffer.At,at,
                    NativeResearchMonetaryScenario.Domain,1,1);
                Check(originalSupport.Length==target.MatureOrigins&&originalSupport.Select(x=>x.Day).Distinct().Count()==target.MatureDays,
                    "EQ_READBACK_ORIGINAL_SUPPORT_PARITY");
                active=new Book("INDEPENDENT_NEXT_"+((at-from)/Hour+1)+"_"+target.Rank,env,work,output,target.Symbol);
                active.Clock(at);Check(active.BeginIndependentObservation(fixedOffer!,at),"EQ_READBACK_ORIGINAL_ISSUE_UNAVAILABLE");
                activeTarget=target;issued++;return;
            }
            if(m.AvailabilityAwareObservation)
            {
                clockOrdinal++;
                Check(discoveryClocks.Add(at),"DISCOVERY_DUPLICATE_CLOCK");
                var inputs=new Dictionary<(string Symbol,int H,int Side),object>();
                foreach(string s in m.Symbols)
                    foreach(int queryHorizon in new[]{1,2})
                        foreach(int querySide in new[]{1,-1})
                            inputs.Add((s,queryHorizon,querySide),env.InspectDiscoveryInputs(s,queryHorizon,querySide,at));
                var offers=m.Symbols.SelectMany(s=>new[]{1,2}.SelectMany(h=>env.BuildAll(s,h,at,(side,reason)=>
                {
                    Check(discoveryIdentities.Add((at,s,h,side)),"DISCOVERY_DUPLICATE_IDENTITY");
                    var key=(s,h,side,reason);discovery[key]=discovery.GetValueOrDefault(key)+1;
                    Check(inputs.Remove((s,h,side),out var input),"DISCOVERY_INPUT_IDENTITY");
                    discoveryRows.Add(new{At=at,Symbol=s,H=h,Side=side,FirstGate=reason,Inputs=input});
                }))).ToArray();
                Check(inputs.Count==0,"DISCOVERY_INPUT_CENSUS_COMPLETE");
                if(offers.Length>0)availableClocks++;
                foreach(var availableOffer in offers)probes.Add(probe.Book.ProbeObservationConsumption(availableOffer,at));
                if(active is not null){activeAtClock++;decisions.Add(new{At=at,Available=offers.Length,Status="ACTIVE_CYCLE",Attempts=0});return;}
                attempted++;
                // Prioritize filling a causal support deficit, never realized
                // payoff. Same-symbol/side/horizon support and maturity gates
                // remain unchanged; inspect all available offers.
                var ordered=offers.Select(offer=>{
                    var g=(offer.Symbol,offer.Side,offer.H);
                    var mature=NativeCausalMonetaryCalibration.SelectCompleteCycles(env.ReferenceCycles.Concat(env.IndependentCycles),
                        offer.Symbol,offer.Side,offer.H,offer.ForecastOrigin>0?offer.ForecastOrigin:offer.At,at,
                        NativeResearchMonetaryScenario.Domain,1,1);
                    int n=mature.Length,days=mature.Select(x=>x.Day).Distinct().Count();
                    return new{Offer=offer,Group=g,Origins=n,Days=days,Supported=n>=24&&days>=5,
                        NeedDays=Math.Max(0,5-days),NeedOrigins=Math.Max(0,24-n),Attempts=attemptedByGroup.GetValueOrDefault(g)};
                }).OrderBy(x=>x.Supported).ThenBy(x=>x.NeedDays).ThenBy(x=>x.NeedOrigins).ThenBy(x=>x.Attempts)
                    .ThenBy(x=>x.Offer.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Offer.H).ThenBy(x=>x.Offer.Side).ToArray();
                int tries=0;bool accepted=false;
                foreach(var x in ordered)
                {
                    tries++;candidateAttempts++;attemptedByGroup[x.Group]=attemptedByGroup.GetValueOrDefault(x.Group)+1;
                    var nextObserver=new Book((m.HorizonAwareObservation?"INDEPENDENT_HORIZON_":"INDEPENDENT_NEXT_")+clockOrdinal+"_"+tries,env,work,output,x.Offer.Symbol);
                    nextObserver.Clock(at);
                    bool ok=nextObserver.BeginIndependentObservation(x.Offer,at,out var refusal);
                    Count(refusal);
                    decisions.Add(new{At=at,Available=offers.Length,x.Offer.Symbol,x.Offer.Side,x.Offer.H,
                        MatureOrigins=x.Origins,MatureDays=x.Days,Status=refusal,Issued=ok,Rank=tries});
                    if(ok){active=nextObserver;issued++;accepted=true;break;}
                    nextObserver.DisposeObservationJournals();
                }
                if(offers.Length==0){Count("NO_AVAILABLE_OFFER");decisions.Add(new{At=at,Available=0,Status="NO_AVAILABLE_OFFER",Attempts=0});}
                else if(!accepted)Count("ALL_AVAILABLE_REFUSED");
                return;
            }
            var symbol=m.Symbols[(int)(clockOrdinal%m.Symbols.Length)];
            int side=(clockOrdinal/m.Symbols.Length)%2==0?1:-1;
            int h=(clockOrdinal/(2*m.Symbols.Length))%2==0?1:2;clockOrdinal++;
            var offer=env.BuildAll(symbol,h,at).SingleOrDefault(x=>x.Side==side);
            if(offer is not null)probes.Add(probe.Book.ProbeObservationConsumption(offer,at));
            if(active is not null)return;
            attempted++;
            if(offer is null)return;
            var candidate=new Book("INDEPENDENT_"+clockOrdinal,env,work,output,symbol);
            candidate.Clock(at);
            if(candidate.BeginIndependentObservation(offer,at)){active=candidate;issued++;}
            else candidate.DisposeObservationJournals();
        }
        try
        {
            using var raw=File.OpenRead(Path.Combine(work,m.Ticks));using var gz=new GZipStream(raw,CompressionMode.Decompress);
            using var reader=new BinaryReader(gz);Tick? next=Next(reader);
            while(next is not null&&next.At<until)
            {
                long at=next.At;
                while(cursor<clocks.Length&&clocks[cursor]<at)Clock(clocks[cursor++]);
                do{env.Update(next);rows++;next=Next(reader);}while(next is not null&&next.At==at);
                if(cursor<clocks.Length&&clocks[cursor]==at)Clock(clocks[cursor++]);
                if(at>=from&&active is not null){ReleaseSeeds(at);active.Tick(at);Complete(at);}
            }
            while(cursor<clocks.Length)Clock(clocks[cursor++]);
            if(m.ObservationEqWitnessReadback)
            {
                Write(Path.Combine(output,"eq-readback.json"),new{From=from,Until=until,ExpectedTargets=14,Issued=issued,
                    Completed=eqReadbacks.Count,TerminalParityCount=eqParity.Count,AllRecoverableTerminalParity=eqParity.SetEquals(targetByAt.Keys),
                    OriginalPathFullyComparable=false,EqAuthorityRestored=false,Censored=active is not null,Rows=eqReadbacks,OriginalPolicyReoptimized=false,
                    NewlyQualified=0,SourceBrokerRequests=0,Orders=0});
                Check(issued==14&&eqReadbacks.Count==14&&active is null,"EQ_READBACK_TARGET_COMPLETENESS");
                Check(eqParity.Count==14&&eqParity.SetEquals(targetByAt.Keys),"EQ_READBACK_ALL_RECOVERABLE_TERMINAL_PARITY");
                return 0;
            }
            // Censor a still-open episode at the boundary. Never force a close
            // merely to make a label available to the learning bank.
            var newRows=env.IndependentCycles.Where(x=>!seed.Any(s=>s.Id==x.Id)).ToArray();
            if(m.AvailabilityAwareObservation)
                Write(Path.Combine(output,"availability-receipt.json"),new{Scheduled=clockOrdinal,AvailableClocks=availableClocks,
                    ActiveAtClock=activeAtClock,AttemptedClocks=attempted,CandidateAttempts=candidateAttempts,Reasons=reasons,
                    SeedMatured=seed.Length,Decisions=decisions,SupportThresholdOrigins=24,SupportThresholdDays=5,
                    CensoredLifecycle=active?.ObservationLifecycle(),
                    SamplingUsesRealizedPayoff=false,OneActiveIsolatedEpisode=true,PortfolioEvaluated=false,Orders=0});
            if(m.AvailabilityAwareObservation)
            {
                long expected=clockOrdinal*m.Symbols.Length*4;
                Check(discovery.Values.Sum()==expected&&discoveryIdentities.Count==expected&&discoveryRows.Count==expected&&
                    discoveryClocks.SetEquals(Enumerable.Range(0,(int)((until-from)/Hour)).Select(i=>from+i*Hour+15000L)),
                    "DISCOVERY_PRE_OFFER_CENSUS_COMPLETE");
                Write(Path.Combine(output,"discovery-identities.json"),discoveryRows);
                Write(Path.Combine(output,"discovery-funnel.json"),new{ExpectedCombinations=expected,
                    ActualCombinations=discovery.Values.Sum(),Rows=discovery.OrderBy(x=>x.Key.Symbol,StringComparer.Ordinal)
                        .ThenBy(x=>x.Key.H).ThenBy(x=>x.Key.Side).ThenBy(x=>x.Key.Reason,StringComparer.Ordinal)
                        .Select(x=>new{x.Key.Symbol,x.Key.H,x.Key.Side,x.Key.Reason,Count=x.Value}),
                    FirstPreOfferGateOnly=false,ConcurrentInputAuthorityRecorded=true,DependentLaterGatesNotEvaluated=true,
                    UniqueIdentities=discoveryIdentities.Count,DecisionPolicyChanged=false,ExecutableAuthority=false,Orders=0});
                env.WriteGapAuthority(work,output);
            }
            Write(Path.Combine(output,"observation-result.json"),new{From=from,Until=until,QuoteRows=rows,Scheduled=clockOrdinal,
                Attempted=attempted,Issued=issued,Matured=newRows.Length,Censored=active is not null,
                Positive=newRows.Count(x=>x.NetEur>0),Negative=newRows.Count(x=>x.NetEur<0),
                Zero=newRows.Count(x=>x.NetEur==0),Probes=probes,Terminal=terminal,
                PortfolioEvaluated=false,ObserverFundsTransferred=false,Orders=0,OriginalPoliciesReplayed=0,
                OriginalForecastsRefitted=0,HistoricalBrokerAuthorityCertified=false,ContinuousDrawdownCertified=false,
                AnnualQualification=false,CloudActivated=false});
            // Only aggregate classifications are public; monetary rows remain private.
            Write(Path.Combine(output,"gap-classification.json"),env.ClassifiedGaps.Select(x=>new{x.Key,
                x.Value.FreshCoveredPairs,x.Value.DiscontinuousPairs,
                DiscontinuousMaximumDominates=x.Value.DiscontinuousMaximum>x.Value.FreshCoveredMaximum,
                ReservePreserved=x.Value.AllObservedMaximum==env.Gap[x.Key]}).ToArray());
            Write(Path.Combine(work,"observation-private.json"),newRows);
            return 0;
        }
        finally{active?.DisposeObservationJournals();}
    }
    /// <summary>
    /// MAI-22: Full-window no-offer discovery funnel census aggregated per ISO week over [ObservationStart ?? From, Until).
    /// Pure read-only discovery observation using the canonical EnvironmentData.BuildAll pre-offer gate funnel;
    /// zero orders, zero portfolio evaluation, strictly EconomicStatus = UNDEMONSTRATED.
    /// </summary>
    static int EvaluateNoOfferCensus(string root,string output)
    {
        string work=Path.Combine(root,"model-input");
        if(!File.Exists(Path.Combine(work,"manifest.json"))) work=root;
        var m=Read<Manifest>(Path.Combine(work,"manifest.json"));
        Check(m.From<m.Until,"NO_OFFER_CENSUS_WINDOW_INVALID");
        long obsStart=m.ObservationStart is long os&&os>=m.From&&os<m.Until?os:m.From;
        long until=m.Until;
        EnvironmentData env;
        var obsForecastsPath=Path.Combine(work,"observation-forecasts.json");
        var obsOriginsPath=Path.Combine(work,"observation-origins.json");
        if(File.Exists(obsForecastsPath)&&File.Exists(obsOriginsPath))
        {
            var forecasts=Read<Frozen[]>(obsForecastsPath);
            var receipts=Read<NativeRealizationOrigin[]>(obsOriginsPath);
            var maturity=receipts.Where(x=>x.AvailableAt.HasValue).ToDictionary(x=>(x.Symbol,x.At),x=>x.AvailableAt!.Value);
            env=new EnvironmentData(work,forecasts,maturity,null);
        }
        else env=new EnvironmentData(work);

        Directory.CreateDirectory(output);
        static string IsoWeekKey(long ms)
        {
            var dt=DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
            return string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{System.Globalization.ISOWeek.GetYear(dt):D4}-W{System.Globalization.ISOWeek.GetWeekOfYear(dt):D2}");
        }

        var overall=new Dictionary<(string Symbol,int H,int Side,string Reason),long>();
        var overallReasons=new Dictionary<string,long>(StringComparer.Ordinal);
        var weekClocks=new Dictionary<string,long>(StringComparer.Ordinal);
        var weekAvailable=new Dictionary<string,long>(StringComparer.Ordinal);
        var weekNoOffer=new Dictionary<string,long>(StringComparer.Ordinal);
        var weekOffers=new Dictionary<string,long>(StringComparer.Ordinal);
        var weekReasons=new Dictionary<string,Dictionary<string,long>>(StringComparer.Ordinal);
        var weekSymbols=new Dictionary<string,Dictionary<string,long>>(StringComparer.Ordinal);
        long scheduledClocks=0,availableClocks=0,noOfferClocks=0,totalOffers=0,quoteRows=0;

        long firstClock=(obsStart/Hour)*Hour+15000L;
        if(firstClock<obsStart) firstClock+=Hour;
        var clockList=new List<long>();
        for(long c=firstClock;c<until;c+=Hour) clockList.Add(c);
        var clocks=clockList.ToArray();
        int cursor=0;

        void RunClock(long at)
        {
            scheduledClocks++;
            var wk=IsoWeekKey(at);
            weekClocks[wk]=weekClocks.GetValueOrDefault(wk)+1;
            if(!weekReasons.TryGetValue(wk,out var wr)) weekReasons[wk]=wr=new Dictionary<string,long>(StringComparer.Ordinal);
            if(!weekSymbols.TryGetValue(wk,out var ws)) weekSymbols[wk]=ws=new Dictionary<string,long>(StringComparer.Ordinal);
            var offers=m.Symbols.SelectMany(s=>new[]{1,2}.SelectMany(h=>env.BuildAll(s,h,at,(side,reason)=>
            {
                var k=(s,h,side,reason);
                overall[k]=overall.GetValueOrDefault(k)+1;
                overallReasons[reason]=overallReasons.GetValueOrDefault(reason)+1;
                wr[reason]=wr.GetValueOrDefault(reason)+1;
                ws[s]=ws.GetValueOrDefault(s)+1;
            }))).ToArray();
            if(offers.Length>0){availableClocks++;weekAvailable[wk]=weekAvailable.GetValueOrDefault(wk)+1;totalOffers+=offers.Length;weekOffers[wk]=weekOffers.GetValueOrDefault(wk)+offers.Length;}
            else{noOfferClocks++;weekNoOffer[wk]=weekNoOffer.GetValueOrDefault(wk)+1;}
        }

        var ticksPath=Path.Combine(work,m.Ticks);
        Check(File.Exists(ticksPath),"NO_OFFER_CENSUS_TICKS_FILE_MISSING");
        {
            using var raw=File.OpenRead(ticksPath);
            using Stream tickStream=m.Ticks.EndsWith(".gz",StringComparison.Ordinal)?new GZipStream(raw,CompressionMode.Decompress,true):raw;
            using var reader=new BinaryReader(tickStream);
            Tick? next=Next(reader);
            while(next is not null&&next.At<until)
            {
                long at=next.At;
                while(cursor<clocks.Length&&clocks[cursor]<at) RunClock(clocks[cursor++]);
                do{env.Update(next);quoteRows++;next=Next(reader);}while(next is not null&&next.At==at);
                if(cursor<clocks.Length&&clocks[cursor]==at) RunClock(clocks[cursor++]);
            }
        }
        while(cursor<clocks.Length) RunClock(clocks[cursor++]);

        long expected=scheduledClocks*m.Symbols.Length*4L;
        var perIsoWeek=weekClocks.Keys.OrderBy(k=>k,StringComparer.Ordinal).ToDictionary(
            wk=>wk,
            wk=>new{
                ScheduledClocks=weekClocks.GetValueOrDefault(wk),
                AvailableClocks=weekAvailable.GetValueOrDefault(wk),
                NoOfferClocks=weekNoOffer.GetValueOrDefault(wk),
                TotalOffers=weekOffers.GetValueOrDefault(wk),
                Reasons=weekReasons[wk].OrderBy(x=>x.Key,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.Value),
                EvaluatedBySymbol=weekSymbols[wk].OrderBy(x=>x.Key,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.Value),
            });
        Write(Path.Combine(output,"discovery-funnel.json"),new{
            Schema="mxm.annual_monetary_book.no_offer_census.v1",
            From=m.From,ObservationStart=obsStart,Until=until,
            ScheduledClocks=scheduledClocks,AvailableClocks=availableClocks,NoOfferClocks=noOfferClocks,
            TotalOffers=totalOffers,ExpectedCombinations=expected,ActualCombinations=overall.Values.Sum(),
            OverallReasons=overallReasons.OrderBy(x=>x.Key,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.Value),
            Rows=overall.OrderBy(x=>x.Key.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Key.H).ThenBy(x=>x.Key.Side).ThenBy(x=>x.Key.Reason,StringComparer.Ordinal)
                .Select(x=>new{x.Key.Symbol,x.Key.H,x.Key.Side,x.Key.Reason,Count=x.Value}).ToArray(),
            PerIsoWeek=perIsoWeek,
            EconomicStatus="UNDEMONSTRATED",PortfolioEvaluated=false,Orders=0,AnnualQualification=false,
        });
        Write(Path.Combine(output,"census-summary.json"),new{
            From=m.From,ObservationStart=obsStart,Until=until,QuoteRows=quoteRows,
            ScheduledClocks=scheduledClocks,AvailableClocks=availableClocks,NoOfferClocks=noOfferClocks,
            TotalOffers=totalOffers,IsoWeeksCovered=perIsoWeek.Count,
            OverallReasons=overallReasons.OrderBy(x=>x.Key,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.Value),
            EconomicStatus="UNDEMONSTRATED",PortfolioEvaluated=false,Orders=0,AnnualQualification=false,CloudActivated=false,
        });
        return 0;
    }
    sealed class ObservationProbe:IDisposable
    {
        public Book Book {get;}
        public ObservationProbe(Book book){Book=book;}
        public void Dispose()=>Book.DisposeObservationJournals();
    }
}
