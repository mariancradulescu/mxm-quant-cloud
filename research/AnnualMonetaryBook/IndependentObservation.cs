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
    sealed partial class Book
    {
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
        long from=m.AvailabilityAwareObservation?1733616000000L:1733011200000L,until=m.AvailabilityAwareObservation?1734220800000L:1733616000000L;
        Check(m.From==1727740800000L&&m.Until==until&&(!m.AvailabilityAwareObservation||m.ObservationStart==from),"INDEPENDENT_BOUNDED_WINDOW");
        var forecasts=Read<Frozen[]>(Path.Combine(work,"observation-forecasts.json"));
        var receipts=Read<NativeRealizationOrigin[]>(Path.Combine(work,"observation-origins.json"));
        var maturity=receipts.Where(x=>x.AvailableAt.HasValue).ToDictionary(x=>(x.Symbol,x.At),x=>x.AvailableAt!.Value);
        var env=new EnvironmentData(work,forecasts,maturity);
        var seed=m.AvailabilityAwareObservation?Read<NativeCompleteCycleOutcome[]>(Path.Combine(work,"observer-seed.json")):Array.Empty<NativeCompleteCycleOutcome>();
        Check(seed.Length==(m.AvailabilityAwareObservation?2:0)&&seed.All(x=>x.MonetaryComplete&&!x.CurrentPolicy&&
            x.PolicySource==IndependentObservationPolicy&&x.AvailableAt<from)&&seed.Select(x=>x.Id).Distinct().Count()==seed.Length,
            "INDEPENDENT_PRIOR_MATURE_SEED");
        env.IndependentCycles.AddRange(seed);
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
            if(row is not null)
            {
                Check(row.AvailableAt<=at&&!env.IndependentCycles.Any(x=>x.Id==row.Id),"INDEPENDENT_RELEASE_IDENTITY");
                env.IndependentCycles.Add(row);
            }
            if(m.AvailabilityAwareObservation)terminal.Add(new{At=at,Matured=row is not null,Lifecycle=active.ObservationLifecycle()});
            else terminal.Add(new{At=at,Matured=row is not null});
            active.DisposeObservationJournals();active=null;
        }
        void Clock(long at)
        {
            env.ObserveFundingAt(at);
            if(active is not null){active.Clock(at);Complete(at);}
            if(at<from||at%Hour!=15000)return;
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
                    var nextObserver=new Book("INDEPENDENT_NEXT_"+clockOrdinal+"_"+tries,env,work,output,x.Offer.Symbol);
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
                if(at>=from&&active is not null){active.Tick(at);Complete(at);}
            }
            while(cursor<clocks.Length)Clock(clocks[cursor++]);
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
    sealed class ObservationProbe:IDisposable
    {
        public Book Book {get;}
        public ObservationProbe(Book book){Book=book;}
        public void Dispose()=>Book.DisposeObservationJournals();
    }
}
