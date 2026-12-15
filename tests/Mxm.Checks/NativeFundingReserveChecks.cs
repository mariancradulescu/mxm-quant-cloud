using Mxm.Core;
using Mxm.Cloud;
using System.Text.Json;
using static Cpe1IntegratedEconomicChecks;

internal static class NativeFundingReserveChecks
{
    const long M5=300_000;
    static readonly long Origin=new DateTimeOffset(2026,11,23,21,45,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    static readonly string Proof=new string('a',64);
    static long Clock(int slot)=>Origin+slot*M5;

    static Ucp1Frame Observation(int slot,decimal bid,decimal? offer=0m,decimal? margin=null)
    {
        var frame=Frame(Origin,Clock(slot),bid,unknownSwap:true);
        var market=Named(frame.Markets.Single(),"EURUSD",margin);
        return frame with {Markets=new[]{market with {FundingOffers=offer is decimal cap?
            new[]{new NativeFundingOfferEvidence(market.Symbol,1,1m,frame.At,frame.At,
                frame.At+M5,frame.At+M5,cap,Proof)}:null}}};
    }

    static NativeAccruedFundingEvidence Evidence(LedgerEvent fill,int through,int available,
        decimal? exact=null,decimal? ceiling=null)
        =>new(fill.PositionId,fill.Symbol,fill.Side,fill.Units,fill.At,
            Clock(through),Clock(available),exact,ceiling,Proof);

    static NativeUnifiedPortfolioEngine Engine()=>new("CPE1_ECONOMIC",reserveAccruedFunding:true);

    static void BoundedAfterClose(Action<bool,string> check)
    {
        var engine=Engine();
        var adapter=new NativeUnifiedCloudParityAdapter("CPE1_ECONOMIC",reserveAccruedFunding:true);
        Ucp1FrameResult Step(Ucp1Frame frame)
        {
            var result=engine.Advance(frame);
            check(result==adapter.Observe(frame) &&
                JsonSerializer.Serialize(engine.OriginalModelEvents)==JsonSerializer.Serialize(adapter.ModelFacts),
                "Funding-aware Replay and Cloud adapter preserve eventwise parity");
            return result;
        }
        check(Step(Observation(1,100.95m)).FundingCapital is {PendingOpenMarginEur:1m},
            "Funding-aware OPEN intent reserves pending margin");
        Step(Observation(2,100.95m));
        var fill=engine.OriginalModelEvents.Single(e=>e.Kind=="OPEN_FILL");

        // Exercise the real checkpoint constructor and the reservation producer
        // against a funded HELD ledger, not a detached malformed DTO.
        var validCheckpoint=JsonSerializer.Deserialize<Ucp1Checkpoint>(engine.Checkpoint())!;
        var plan=validCheckpoint.Plans[fill.PositionId];
        void RejectPlan(Dictionary<string,Ucp1Plan> changed)
        {
            bool refused=false;
            try{NativeUnifiedPortfolioEngine.Restore(JsonSerializer.Serialize(validCheckpoint with {Plans=changed}));}
            catch(ArgumentException e){refused=e.Message=="CPE1_RESERVATION_PLAN_AUTHORITY";}
            check(refused,"actual held restoration refuses missing/mismatched/negative reservation authority");
        }
        var missing=new Dictionary<string,Ucp1Plan>(validCheckpoint.Plans);
        missing.Remove(fill.PositionId);RejectPlan(missing);
        foreach(var bad in new[]{plan with {RiskEur=-1m},plan with {Symbol="OTHER"},
            plan with {Side=-plan.Side},plan with {Id="OTHER"},plan with {Integrated=null}})
        {
            var changed=new Dictionary<string,Ucp1Plan>(validCheckpoint.Plans);
            changed[fill.PositionId]=bad;RejectPlan(changed);
        }
        var zero=new Dictionary<string,Ucp1Plan>(validCheckpoint.Plans);
        zero[fill.PositionId]=plan with {RiskEur=0m};
        check(NativeUnifiedPortfolioEngine.RequireCpe1ReservationRisk(zero,fill.PositionId,fill.Symbol,fill.Side)==0m,
            "explicit valid plan zero is distinct from missing authority");
        var wire=System.Text.Json.Nodes.JsonNode.Parse(engine.Checkpoint())!;
        wire["Plans"]![fill.PositionId]!.AsObject().Remove("RiskEur");
        bool absentRefused=false;
        try{NativeUnifiedPortfolioEngine.Restore(wire.ToJsonString());}
        catch(JsonException){absentRefused=true;}
        check(absentRefused,"absent serialized risk is not silently deserialized as zero");
        check(NativeUnifiedPortfolioEngine.Restore(engine.Checkpoint()).ModelSummary==engine.ModelSummary,
            "valid funded checkpoint restores unchanged before protective close");

        var invalid=Observation(3,100.11m) with {FundingEvidence=new[]{Evidence(fill,3,4,ceiling:.4m)}};
        var before=engine.Checkpoint();
        try
        {
            engine.Advance(invalid);
            check(false,"Prospective funding evidence with future availability must fail");
        }
        catch(ArgumentException)
        {
            check(engine.Checkpoint()==before,"Rejected funding proof leaves engine and ledger untouched");
        }

        var protection=Step(Observation(3,100.11m));
        check(protection is {Held:1,Pending:1,FundingCapital:{HeldMarginEur:1m,
            PendingOpenMarginEur:0m,OutstandingHeldWindows:1,DemonstrableEquityEur:null}},
            "Unbounded held financing blocks new risk and preserves protective CLOSE margin");
        var flat=Step(Observation(4,100.10m));
        check(flat is {Held:0,Pending:0,FundingCapital:{HeldMarginEur:0m,
            OutstandingClosedWindows:1,OutstandingDebitCeilingEur:null,ReconciledClosedModelNetEur:null}},
            "Settled CLOSE releases position margin while the unbounded historical liability persists");
        check(engine.CompleteModelTrips.Single().EconomicEvidence is
            {ConditionalNetKnown:false,ClosedNetEur:null,RealizedNetR:null},
            "Unreconciled funding censors episode NET and realized R");

        engine=NativeUnifiedPortfolioEngine.Restore(engine.Checkpoint());
        adapter.Restore(adapter.Checkpoint());
        var stillBlocked=Step(Observation(5,100.95m));
        check(stillBlocked.Proposed>flat.Proposed && stillBlocked.Admitted==flat.Admitted &&
            stillBlocked.FundingCapital?.DemonstrableFreeMarginEur is null,
            "Unbounded closed debt preserves detector activity while later admissions remain unfunded");
        var bounded=Step(Observation(6,100.95m) with
            {FundingEvidence=new[]{Evidence(fill,4,6,ceiling:.40m)}});
        check(bounded is {Pending:1,FundingCapital:{OutstandingClosedWindows:1,
            OutstandingDebitCeilingEur:.40m,PostedFinancingEur:0m,ReconciledClosedModelNetEur:null}} &&
            bounded.FundingCapital.DemonstrableFreeMarginEur==bounded.ModelBook.CashEur-1.40m &&
            bounded.ModelBook.CashEur==flat.ModelBook.CashEur,
            "Authenticated ceiling state reserves only proven debit and pending margin, without booking hypothetical cash");

        var rejected=Step(Observation(7,100.95m,margin:250m));
        check(rejected is {Held:0,Pending:0,FundingCapital.OutstandingDebitCeilingEur:.40m} &&
            engine.OriginalModelEvents.Count(e=>e.Kind=="OPEN_FILL")==1 &&
            rejected.ModelBook.CashEur==flat.ModelBook.CashEur,
            "Later fill rechecks margin after reserve and preserves the one ledger");
    }

    static void ConfirmedSettlement(Action<bool,string> check)
    {
        var engine=Engine();
        check(engine.Advance(Observation(1,100.95m,offer:null)) is {Proposed:>0,Admitted:0},
            "New opportunity without its causal funding ceiling stays WAIT");
        engine.Advance(Observation(2,100.95m));
        engine.Advance(Observation(3,100.95m));
        var fill=engine.OriginalModelEvents.Single(e=>e.Kind=="OPEN_FILL");
        var closing=Observation(4,100.11m) with {FundingEvidence=new[]{Evidence(fill,4,4,exact:-.20m)}};
        var held=engine.Advance(closing);
        check(held.FundingCapital is {PostedFinancingEur:-.20m,OutstandingDebitCeilingEur:0m},
            "Known funding posts to the existing cash ledger");
        engine=NativeUnifiedPortfolioEngine.Restore(engine.Checkpoint());
        var flat=engine.Advance(Observation(5,100.10m) with {FundingEvidence=new[]{Evidence(fill,5,5,exact:-.20m)}});
        var audit=new NativeFundedLedger();
        foreach(var fact in engine.OriginalModelEvents)audit.Apply(fact);
        check(audit.Summary()==engine.ModelSummary &&
            flat.FundingCapital?.ReconciledClosedModelNetEur==engine.ModelSummary.ClosedNetEur &&
            audit.ClosedFragments().Single().FinancingEur==.20m &&
            engine.OriginalModelEvents.Count(e=>e.Kind=="FINANCING"&&e.EvidenceHash==Proof&&
                e.AvailableAt==Clock(4)&&e.CalibratedThrough==Clock(4))==1,
            "Repeated cumulative funding evidence and restore yield one settled debit and exact ledger reconciliation");
    }

    static void LateExactSettlement(Action<bool,string> check,decimal amount)
    {
        var engine=Engine();
        var adapter=new NativeUnifiedCloudParityAdapter("CPE1_ECONOMIC",reserveAccruedFunding:true);
        Ucp1FrameResult Step(Ucp1Frame frame)
        {
            var result=engine.Advance(frame);
            check(result==adapter.Observe(frame) &&
                JsonSerializer.Serialize(engine.OriginalModelEvents)==JsonSerializer.Serialize(adapter.ModelFacts),
                "Late funding Core/Cloud adapter parity");
            return result;
        }
        Step(Observation(1,100.95m));
        Step(Observation(2,100.95m));
        var fill=engine.OriginalModelEvents.Single(x=>x.Kind=="OPEN_FILL");
        Step(Observation(3,100.11m));
        var flat=Step(Observation(4,100.10m));
        var original=engine.OriginalModelEvents.Single(x=>x.Kind=="CLOSE_FILL");
        var episode=engine.CompleteModelTrips.Single();
        check(flat.FundingCapital?.OutstandingClosedWindows==1,"Late funding obligation survives close");
        check(engine.ReconciledModelEpisodes.Length==0,"No scoreable NET before late financing is observed");
        engine=NativeUnifiedPortfolioEngine.Restore(engine.Checkpoint());
        adapter.Restore(adapter.Checkpoint());
        var proof=Evidence(fill,4,6,exact:amount);
        var settled=Step(Observation(6,100.95m,offer:null) with {FundingEvidence=new[]{proof}});
        check(settled.FundingCapital is {OutstandingClosedWindows:0,OutstandingDebitCeilingEur:0m} &&
            settled.FundingCapital.PostedFinancingEur==amount &&
            settled.FundingCapital.ReconciledClosedModelNetEur==flat.ModelBook.ClosedNetEur+amount &&
            settled.ModelBook.CashEur==flat.ModelBook.CashEur+amount &&
            settled.ModelBook.CompleteRoundTrips==flat.ModelBook.CompleteRoundTrips,
            "Late exact debit or credit settles the obligation once in the common cash ledger");
        var published=engine.ReconciledModelEpisodes.Single();
        check(published.AvailableAt==Clock(6) &&
            published.Evidence.ClosedNetEur==settled.ModelBook.ClosedNetEur &&
            published.Evidence.RealizedNetR==settled.ModelBook.ClosedNetEur/published.Evidence.ReservedRiskEur &&
            adapter.ReconciledModelEpisodes.Single()==published,
            "Original censored episode publishes causal derived NET and R into both adapters");
        engine=NativeUnifiedPortfolioEngine.Restore(engine.Checkpoint());
        adapter.Restore(adapter.Checkpoint());
        var repeated=Step(Observation(7,100.95m,offer:null) with {FundingEvidence=new[]{proof}});
        check(repeated.ModelBook.CashEur==settled.ModelBook.CashEur &&
            engine.ReconciledModelEpisodes.Single()==published &&
            engine.OriginalModelEvents.Count(x=>x.Kind=="CLOSED_FUNDING_SETTLEMENT")==1 &&
            JsonSerializer.Serialize(engine.OriginalModelEvents.Single(x=>x.Kind=="CLOSE_FILL"))==JsonSerializer.Serialize(original) &&
            JsonSerializer.Serialize(engine.CompleteModelTrips.Single())==JsonSerializer.Serialize(episode),
            "Repeated proof after checkpoint neither double books nor rewrites original close or episode");
        var before=engine.Checkpoint();
        try
        {
            engine.Advance(Observation(8,100.95m,offer:null) with
                {FundingEvidence=new[]{proof with {ExactSignedEur=amount+1m}}});
            check(false,"Conflicting settled funding evidence must fail");
        }
        catch(ArgumentException)
        {
            check(engine.Checkpoint()==before,"Conflicting settled evidence leaves state unchanged");
        }
        var audit=new NativeFundedLedger();
        foreach(var fact in engine.OriginalModelEvents)
        {
            audit.Apply(fact);
            audit=NativeFundedLedger.Restore(audit.Checkpoint());
            audit.Apply(fact);
        }
        var adjustment=audit.ClosedFundingSettlements().Single();
        var posted=engine.OriginalModelEvents.Single(x=>x.Kind=="CLOSED_FUNDING_SETTLEMENT");
        foreach(var forged in new[]{posted with {EventId=posted.EventId+"/duplicate",At=Clock(7)},
            posted with {EventId=posted.EventId+"/shifted",At=Clock(7),FundingFromExclusive=fill.At+1}})
        {
            var saved=audit.Checkpoint();
            try
            {
                audit.Apply(forged);
                check(false,"Alternate event id cannot settle a closed window twice");
            }
            catch(ArgumentException)
            {
                check(audit.Checkpoint()==saved,"Duplicate window rejection leaves restored ledger unchanged");
            }
        }
        // Even the first posting cannot shorten the closed exposure.
        var clean=new NativeFundedLedger();
        foreach(var fact in engine.OriginalModelEvents.TakeWhile(x=>x.EventId!=posted.EventId))clean.Apply(fact);
        var cleanSaved=clean.Checkpoint();
        try
        {
            clean.Apply(posted with {EventId=posted.EventId+"/first-shifted",FundingFromExclusive=fill.At+1});
            check(false,"First closed settlement must match canonical exposure start");
        }
        catch(ArgumentException)
        {
            check(clean.Checkpoint()==cleanSaved,"Noncanonical first settlement leaves ledger unchanged");
        }
        clean=NativeFundedLedger.Restore(clean.Checkpoint());
        try
        {
            clean.Apply(posted with {Side=-posted.Side});
            check(false,"Original direction must still bind an entirely flat restored position");
        }
        catch(ArgumentException)
        {
            check(clean.Checkpoint()==cleanSaved,"Opposite-direction settlement is rejected atomically after CLOSE");
        }
        check(audit.Summary()==engine.ModelSummary &&
            adjustment.PositionId==fill.PositionId && adjustment.SignedDeltaEur==amount &&
            adjustment.ThroughInclusive==Clock(4) && adjustment.PostedAt==Clock(6) &&
            audit.ClosedFragments().Single().NetEur==flat.ModelBook.ClosedNetEur,
            "Independent ledger restart and idempotence preserve separate closed funding settlement");
    }

    static void PartialExposure(Action<bool,string> check)
    {
        var anchored=new NativePortfolioFunding(useEconomicOpening:true);
        anchored.Open("anchor","EURUSD",1,2m,Clock(1));
        anchored.Close("anchor",1m,Clock(2));
        var restoredAnchor=new NativePortfolioFunding(anchored.Checkpoint());
        var anchoredWindows=restoredAnchor.Checkpoint().Exposures;
        check(anchoredWindows.Length==2&&anchoredWindows.All(w=>w.EconomicOpenedAt==Clock(1))&&
            anchoredWindows.Single(w=>w.ClosedAt is null).FromExclusive==Clock(2),
            "REDUCE and checkpoint restore preserve economic opening separate from accounting windows");
        var market=Observation(3,100.95m).Markets.Single();
        NativeFundingOfferEvidence Offer(long end,string? id,long opened,decimal amount)=>new(market.Symbol,1,1m,Clock(1),Clock(1),Clock(4),end,amount,Proof)
            {PositionId=id,EconomicOpenedAt=opened,CoveredFromExclusive=Clock(3)};
        var typed=market with {FundingOffers=new[]{Offer(Clock(4),null,Clock(3),.2m),Offer(Clock(15),null,Clock(3),.5m),
            Offer(Clock(4),"anchor",Clock(1),.3m),Offer(Clock(15),"anchor",Clock(1),.7m)}};
        check(NativePortfolioFunding.OfferDebit(typed,1,1m,Clock(3))==.2m&&
            NativePortfolioFunding.OfferDebit(typed,1,1m,Clock(3),null,Clock(10))==.5m&&
            NativePortfolioFunding.EconomicOfferDebit(typed,1,1m,Clock(3),null,Clock(10),"anchor",Clock(1))==.7m&&
            NativePortfolioFunding.EconomicOfferDebit(typed,1,1m,Clock(3),null,Clock(10),"anchor",Clock(2)) is null,
            "new-entry and held offers require exact identity and shortest adequate unique contractual horizon");
        void TypedDiagnosis(NativeFundingOfferEvidence[] rows,long required,string? id,long opened,
            string reason,decimal? debit,int eligible)
        {
            var frame=market with {FundingOffers=rows};
            var diagnosis=id is null?
                NativePortfolioFunding.DiagnoseOffer(frame,1,1m,Clock(3),null,required):
                NativePortfolioFunding.DiagnoseEconomicOffer(frame,1,1m,Clock(3),null,required,id,opened);
            var actual=id is null?NativePortfolioFunding.OfferDebit(frame,1,1m,Clock(3),null,required):
                NativePortfolioFunding.EconomicOfferDebit(frame,1,1m,Clock(3),null,required,id,opened);
            check(diagnosis.Reason==reason&&diagnosis.DebitEur==debit&&actual==debit&&
                diagnosis.HorizonMatches==eligible,"typed funding diagnosis parity: "+reason);
        }
        var rows=typed.FundingOffers!;
        TypedDiagnosis(rows,0,null,Clock(3),"SUPPORTED",.2m,2);
        TypedDiagnosis(rows.Reverse().ToArray(),0,null,Clock(3),"SUPPORTED",.2m,2);
        TypedDiagnosis(rows,Clock(10),null,Clock(3),"SUPPORTED",.5m,1);
        TypedDiagnosis(rows,Clock(16),null,Clock(3),"REQUESTED_HORIZON_NOT_COVERED",null,0);
        TypedDiagnosis(rows,0,"anchor",Clock(1),"SUPPORTED",.3m,2);
        TypedDiagnosis(rows,0,"anchor",Clock(2),"IDENTITY_MISMATCH",null,0);
        TypedDiagnosis(rows,0,"wrong",Clock(1),"IDENTITY_MISMATCH",null,0);
        TypedDiagnosis(rows.Where(f=>f.PositionId is not null).ToArray(),0,null,Clock(3),"IDENTITY_MISMATCH",null,0);
        TypedDiagnosis(rows.Append(rows[0]).ToArray(),0,null,Clock(3),"NONUNIQUE",null,3);
        TypedDiagnosis(rows.Append(rows[1]).ToArray(),0,null,Clock(3),"SUPPORTED",.2m,3);
        TypedDiagnosis(rows.Append(rows[1]).ToArray(),Clock(10),null,Clock(3),"NONUNIQUE",null,2);
        TypedDiagnosis(new[]{rows[2] with {EffectiveFrom=Clock(2)}},0,"anchor",Clock(1),"AVAILABILITY_OR_EFFECTIVITY",null,0);
        TypedDiagnosis(new[]{rows[0] with {AvailableAt=Clock(3)+1}},0,null,Clock(3),"AVAILABILITY_OR_EFFECTIVITY",null,0);
        TypedDiagnosis(new[]{rows[0] with {CoveredFromExclusive=Clock(2)}},0,null,Clock(3),"IDENTITY_MISMATCH",null,0);
        TypedDiagnosis(new[]{rows[0] with {NextScheduledManagementAt=Clock(3)+1}},0,null,Clock(3),"SUPPORTED",.2m,1);
        TypedDiagnosis(new[]{rows[0] with {NextScheduledManagementAt=Clock(3)+1,CoveredThrough=Clock(3)+1}},0,null,Clock(3),"NEXT_MANAGEMENT_NOT_COVERED",null,0);
        TypedDiagnosis(new[]{rows[0] with {SourceSha256="bad"}},0,null,Clock(3),"AMOUNT_OR_EVIDENCE_INVALID",null,0);
        TypedDiagnosis(new[]{rows[0] with {MaximumDebitEur=0m}},0,null,Clock(3),"SUPPORTED",0m,1);
        TypedDiagnosis(new[]{rows[0] with {MaximumDebitEur=-1m}},0,null,Clock(3),"AMOUNT_OR_EVIDENCE_INVALID",null,0);
        // Legacy evidence cannot be substituted for an ambiguous new-entry
        // typed domain. Explicit held/entry queries bind the typed identity.
        var legacy=rows[0] with {CoveredFromExclusive=null,EconomicOpenedAt=null,MaximumDebitEur=.9m};
        TypedDiagnosis(new[]{legacy},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0]},0,null,Clock(3),"MIXED_OFFER_DOMAINS",null,0);
        TypedDiagnosis(new[]{rows[0],legacy},0,null,Clock(3),"MIXED_OFFER_DOMAINS",null,0);
        TypedDiagnosis(new[]{legacy,rows[2]},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[2]},0,"anchor",Clock(1),"SUPPORTED",.3m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {Side=-1}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {Units=2m}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {ScenarioId="another"}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{rows[0] with {EconomicOpenedAt=null}},0,null,Clock(3),"INVALID_OFFER_DOMAIN",null,0);
        TypedDiagnosis(new[]{rows[0] with {CoveredFromExclusive=null}},0,null,Clock(3),"INVALID_OFFER_DOMAIN",null,0);
        TypedDiagnosis(new[]{legacy with {PositionId="orphan"}},0,null,Clock(3),"IDENTITY_MISMATCH",null,0);
        // Appending evidence outside this causal request cannot change its debit.
        TypedDiagnosis(new[]{legacy,rows[0] with {AvailableAt=Clock(3)+1}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{rows[0],legacy with {AvailableAt=Clock(3)+1}},0,null,Clock(3),"SUPPORTED",.2m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {EffectiveFrom=Clock(3)+1}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {CoveredFromExclusive=Clock(2)}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {EconomicOpenedAt=Clock(2)}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {CoveredThrough=Clock(3)}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy with {CoveredThrough=Clock(15)},rows[0]},Clock(10),null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {EconomicOpenedAt=null,AvailableAt=Clock(3)+1}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0] with {EconomicOpenedAt=null}},0,null,Clock(3),"INVALID_OFFER_DOMAIN",null,0);
        TypedDiagnosis(new[]{legacy,rows[0] with {SourceSha256="bad"}},0,null,Clock(3),"SUPPORTED",.9m,1);
        TypedDiagnosis(new[]{legacy,rows[0],rows[0]},0,null,Clock(3),"MIXED_OFFER_DOMAINS",null,0);
        var explicitEntry=market with {FundingOffers=new[]{legacy,rows[0],rows[2]}};
        check(NativePortfolioFunding.DiagnoseEconomicOffer(explicitEntry,1,1m,Clock(3),null,0,null,Clock(3)) is
            {Reason:"SUPPORTED",DebitEur:.2m,HorizonMatches:1}&&
            NativePortfolioFunding.EconomicOfferDebit(explicitEntry,1,1m,Clock(3),null,0,null,Clock(3))==.2m,
            "Explicit typed entry never consumes untyped evidence in mixed population");
        var funding=new NativePortfolioFunding();
        funding.Open("portfolio-model/A","EURUSD",1,2m,Clock(1));
        var first=new NativeAccruedFundingEvidence("portfolio-model/A","EURUSD",1,2m,
            Clock(1),Clock(2),Clock(2),null,1.5m,Proof);
        funding.Validate(Clock(2),new[]{first});
        funding.Observe(Clock(2),new[]{first},(_,_,_)=>throw new InvalidOperationException());
        funding.Close(first.PositionId,1m,Clock(2));
        var restored=new NativePortfolioFunding(funding.Checkpoint());
        var remainder=first with {Units=1m,FromExclusive=Clock(2),ThroughInclusive=Clock(3),
            AvailableAt=Clock(3),MaximumTotalDebitEur=.5m};
        restored.Validate(Clock(3),new[]{remainder});
        restored.Observe(Clock(3),new[]{remainder},(_,_,_)=>throw new InvalidOperationException());
        var book=new LedgerSummary(300m,299m,20m,279m,300m,0m,1,1,0,0m,false,Proof);
        var capital=restored.Capital(book,15m);
        check(capital is {OutstandingClosedWindows:1,OutstandingHeldWindows:1,
            OutstandingDebitCeilingEur:2m,DemonstrableFreeMarginEur:262m,ReconciledClosedModelNetEur:null},
            "A partial close preserves its original funding window and reserves both remaining held and pending margin");
    }

    static void ReducedPositionSettlement(Action<bool,string> check,string reason)
    {
        Ucp1Frame TwoUnits(int slot)
        {
            var frame=Observation(slot,100.95m);
            var market=frame.Markets.Single();
            var offer=market.FundingOffers!.Single() with {Units=2m};
            return frame with {Markets=new[]{market with
                {Contract=market.Contract with {MinimumUnits=2m},FundingOffers=new[]{offer}}}};
        }

        var engine=Engine();
        engine.Advance(TwoUnits(1));
        engine.Advance(TwoUnits(2));
        engine.Advance(Observation(3,100.95m,offer:null));
        var open=engine.OriginalModelEvents.Single(f=>f.Kind=="OPEN_FILL");
        var saved=JsonSerializer.Deserialize<Ucp1Checkpoint>(engine.Checkpoint())!;
        var session=NativeFundedSession.Restore(saved.Session,"UCP1_MODEL_EUR300_CPE1_ECONOMIC");
        var plan=saved.Plans[open.PositionId];
        // Supply a legal REDUCE decision to the same model lifecycle. The
        // frozen minimum-volume selector is outside this lifecycle test.
        var reduction=NativeSimulatedCloseLifecycle.Advance(session,
            new(open.PositionId,"ADAPT",new(plan.Atr,plan.Equilibrium),plan.Stop,plan.Extreme,plan.LastObservedAt),
            new(Clock(3),Observation(3,100.95m).Markets.Single().Quote,
                Instruction:new(reason,1m),IntegratedManagesProtection:true));
        engine=NativeUnifiedPortfolioEngine.Restore(JsonSerializer.Serialize(saved with
            {Session=session.Checkpoint(),Events=saved.Events.Concat(reduction.AppliedFacts).ToArray()}));
        var reduced=engine.Advance(Observation(4,101.03m,offer:null));
        check(reduced is {Held:1,Pending:0,CloseFills:0,FundingCapital.OutstandingClosedWindows:1} &&
            engine.OriginalModelEvents.Single(f=>f.Kind=="CLOSE_FILL").Units==1m,
            "Native REDUCE preserves remaining held exposure and closes its original funding window");

        var debit=new NativeAccruedFundingEvidence(open.PositionId,open.Symbol,open.Side,2m,
            open.At,Clock(4),Clock(5),-.4m,null,Proof);
        var posted=engine.Advance(Observation(5,101.03m,offer:null) with {FundingEvidence=new[]{debit}});
        check(posted.ModelBook.CashEur==reduced.ModelBook.CashEur-.4m &&
            posted.ModelBook.ClosedNetEur==reduced.ModelBook.ClosedNetEur-.2m &&
            posted.FundingCapital?.ReconciledClosedModelNetEur==posted.ModelBook.ClosedNetEur,
            "Late REDUCE debit posts all cash and realizes only the closed share");
        // Reconstruct from the immutable facts; inspect the held cohort
        // at the actual posting clock, before the final close request.
        var heldLedger=new NativeFundedLedger();
        foreach(var fact in engine.OriginalModelEvents)heldLedger.Apply(fact);
        var money=heldLedger.RemainingMoneyState(open.PositionId,Clock(5),1m,1m);
        var restoredMoney=NativeFundedLedger.Restore(heldLedger.Checkpoint())
            .RemainingMoneyState(open.PositionId,Clock(5),1m,1m);
        check(money is {BookedLateFundingAllocatedToHeld:-.2m,Position.Units:1m}&&money==restoredMoney&&
            heldLedger.Summary()==posted.ModelBook,
            "late funding held share is explicit and reconstructs without changing ledger cash");
        if(money is not null)
            check(NativeRemainingActionEconomics.CurrentLifetimeNet(money)==
                NativeRemainingActionEconomics.CurrentLifetimeNet(money.Position,money.CurrentMark)-.2m,
                "remaining lifetime basis includes only the still-held late funding share");
        engine=NativeUnifiedPortfolioEngine.Restore(engine.Checkpoint());
        var repeat=engine.Advance(Observation(6,100.11m,offer:null) with {FundingEvidence=new[]{debit}});
        check(repeat.ModelBook.CashEur==posted.ModelBook.CashEur && repeat is {Held:1,Pending:1},
            "Repeated REDUCE evidence after restore is idempotent while the final CLOSE is pending");
        var final=engine.Advance(Observation(7,100.1m,offer:null));
        check(final is {Held:0,Pending:0,CloseFills:1} && engine.ReconciledModelEpisodes.Length==0,
            "Final CLOSE releases held margin and its unverified window censors individual NET");
        var credit=debit with {Units=1m,FromExclusive=Clock(4),ThroughInclusive=Clock(7),
            AvailableAt=Clock(8),ExactSignedEur=.1m};
        var settled=engine.Advance(Observation(8,100.1m,offer:null) with {FundingEvidence=new[]{credit}});
        var episode=engine.ReconciledModelEpisodes.Single();
        var independent=new NativeFundedLedger();
        foreach(var fact in engine.OriginalModelEvents)
        {
            independent.Apply(fact);
            independent=NativeFundedLedger.Restore(independent.Checkpoint());
            independent.Apply(fact);
        }
        var parts=independent.ClosedFragments();
        var exactReport=independent.ClosedReport(f=>f.ClosedAt.ToString(System.Globalization.CultureInfo.InvariantCulture));
        check(exactReport.LedgerNetEur==independent.Summary().ClosedNetEur&&
            exactReport.CanonicalLedgerOrderNetEur==exactReport.LedgerNetEur&&
            exactReport.Groups.Sum(g=>g.Fragments)==parts.Length&&exactReport.CompleteEpisodes==1&&
            exactReport.AllocationArithmeticDifferenceEur=="0.0000000000000000000000000000",
            "Shared monetary reporting preserves late funding and exact fragment partition across groups");
        // First appearance is Z then A, while the original source report used ordinal A then Z.
        string ReverseSource(LedgerClosedFragment f)=>f.ClosedAt==parts[0].ClosedAt?"Z":"A";
        var reversedReport=independent.ClosedReport(ReverseSource);
        var originalGroupedNet=parts.GroupBy(ReverseSource).OrderBy(g=>g.Key,StringComparer.Ordinal)
            .Select(g=>g.Select(f=>f.PositionId).Distinct(StringComparer.Ordinal)
                .SelectMany(id=>independent.ReconciledFragments(id,Clock(8)))
                .Where(f=>ReverseSource(f.Original)==g.Key).Sum(f=>f.NetEur)).Sum();
        check(reversedReport.Groups.Select(g=>g.Key).SequenceEqual(new[]{"A","Z"})&&
            reversedReport.LegacyGroupedNetEur==originalGroupedNet&&
            reversedReport.ExactReconciledPropertyNetEur==exactReport.ExactReconciledPropertyNetEur,
            "Source report reproduces ordinal outer grouping rather than first appearance");
        var reconciled=independent.ReconciledFragments(open.PositionId,Clock(8));
        check(reconciled.Select(f=>f.SignedLateFundingEur).SequenceEqual(new[]{-.2m,-.1m}) &&
            independent.ReconciledFragments(open.PositionId,Clock(4)).Single().SignedLateFundingEur==0m,
            "Independent replay attributes debit to both cohorts and final credit only to the remainder");
        check(settled.ModelBook==independent.Summary() && settled.ModelBook.ClosedNetEur==parts.Sum(f=>f.NetEur)-.3m &&
            settled.ModelBook.ClosedNetEur==reconciled.Sum(f=>f.NetEur) &&
            episode.AvailableAt==Clock(8) && episode.Evidence.ClosedNetEur==settled.ModelBook.ClosedNetEur &&
            !engine.CompleteModelTrips.Single().EconomicEvidence!.ConditionalNetKnown,
            "REDUCE, CLOSE, restart, aggregate and causal episode NET reconcile without rewriting fill fragments");
    }

    static void InsufficientOfferCoverage(Action<bool,string> check)
    {
        var engine=Engine();
        var frame=Observation(1,100.95m);
        var market=frame.Markets.Single();
        var offer=market.FundingOffers!.Single();
        var marketClosing=frame with {Markets=new[]{market with
            {FundingOffers=new[]{offer with {NextScheduledManagementAt=frame.At+12*M5}}}}};
        check(engine.Advance(marketClosing) is {Proposed:>0,Pending:0},
            "Funding offer must cover the next verified management clock through a scheduled pause");
        check(engine.Advance(Observation(2,100.95m)) is {Pending:1,Held:0},
            "Funding offer covering the next decision allows a pending entry");
        check(engine.Advance(Observation(3,100.95m,offer:null)) is {Pending:0,Held:0},
            "A stale or withdrawn funding offer cannot support the later OPEN_FILL");
    }

    public static void Run(Action<bool,string> check)
    {
        var frame=Observation(1,100.95m,null);
        var baseMarket=frame.Markets.Single();
        var zeroMarket=baseMarket with {Contract=baseMarket.Contract with {ObservedAtUtcMs=frame.At,
            OriginalBrokerAuthenticated=false,SwapCalculationType=0,LongSwap=0m,ShortSwap=-1m}};
        var position=new NativeRecoveryPosition("P","EURUSD",1,1m,frame.At-M5,100m,0m,1m,90m,120m,"",""); 
        var account=new NativeRecoverySnapshot("SYNTHETIC","EUR",frame.At,300m,300m,1m,299m,0m,
            new[]{position},Array.Empty<NativeRecoveryPending>(),Array.Empty<NativeRecoveryOrder>(),
            Array.Empty<NativeRecoveryDeal>(),Array.Empty<NativeRecoverySettlement>(),Array.Empty<NativeRecoveryCashflow>());
        var offered=NativeCurrentZeroTariffFunding.Attach(zeroMarket,account,frame.At,0m);
        var scenario=offered.NativeCurrentFundingScenarioId;
        check(scenario is not null&&NativePortfolioFunding.OfferDebit(offered,1,1m,frame.At,scenario,frame.At+3600000L)==0m&&
            NativePortfolioFunding.OfferDebit(offered,1,1m,frame.At)==null&&
            NativePortfolioFunding.OfferDebit(offered,-1,1m,frame.At,scenario)==null,
            "explicit zero observed swap AND admin rate yields only a distinct conditional funding offer");
        check(NativePortfolioFunding.EconomicOfferDebit(offered,1,1m,frame.At,scenario,frame.At+14400000L,"P",position.EntryAt)==0m&&
            NativePortfolioFunding.EconomicOfferDebit(offered,1,1m,frame.At,scenario,frame.At+14400000L,"OTHER",position.EntryAt)==null,
            "held future-only zero scenario binds exact position and does not backdate the tariff");
        check(NativePortfolioFunding.OfferDebit(offered,1,1m,frame.At+1,scenario)==null&&
            NativePortfolioFunding.OfferDebit(offered,1,1m,frame.At,scenario,frame.At+14400001L)==null,
            "native zero tariff scenario expires at new decision clock and outside its horizon");
        check(NativeCurrentZeroTariffFunding.Attach(zeroMarket,account,frame.At,null).FundingOffers is null&&
            NativeCurrentZeroTariffFunding.Attach(zeroMarket,account,frame.At,1m).FundingOffers is null,
            "missing or nonzero admin tariff cannot be turned into zero funding");

        BoundedAfterClose(check);
        ConfirmedSettlement(check);
        LateExactSettlement(check,-.40m);
        LateExactSettlement(check,.25m);
        PartialExposure(check);
        ReducedPositionSettlement(check,"INTEGRATED_FAVORABLE_REDUCTION");
        ReducedPositionSettlement(check,NativeSimulatedCloseLifecycle.AdaptiveContinuationReduction);
        InsufficientOfferCoverage(check);
    }
}
