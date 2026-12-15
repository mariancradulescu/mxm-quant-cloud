using Mxm.Core;

internal static class NativeComplementarySourceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L;const long at=10*day;
        var rows=Enumerable.Range(0,72).Select(i=>
        {
            decimal x=i%7-3m,y=i%5-2m;
            return new NativeSourceObservation(day+(i/18)*day+i%18*1000,
                day+(i/18)*day+i%18*1000+1,new[]{x,y,2m*y,x,0m,x,y},x+2m*y,4m,2m);
        }).ToArray();
        var target=new[]{1m,2m,4m,1m,0m,1m,2m};
        var baseline=NativeComplementarySources.Estimate(rows,target,at,0)!;
        var richer=NativeComplementarySources.Estimate(rows,target,at,7)!;
        check(baseline.Rank==1&&richer.Rank==2&&richer.RedundantFeatures.Length==5,
            "complementary regression removes constant and linearly redundant source columns");
        check(richer.ValidationLoss<baseline.ValidationLoss,
            "independent source improves chronological prediction loss in a synthetic known relation");
        var repeated=NativeComplementarySources.Estimate(rows,target,at,4)!;
        check(Math.Abs(repeated.Mean-richer.Mean)<.00000001m,
            "duplicating a complementary source does not multiply its prediction or evidence");
        NativeSourceDayLoss[] localDays=Array.Empty<NativeSourceDayLoss>(),peerDays=Array.Empty<NativeSourceDayLoss>();
        var localFit=NativeComplementarySources.Estimate(rows,target,at,0,captureValidation:x=>localDays=x)!;
        var peerFit=NativeComplementarySources.Estimate(rows,target,at,4,captureValidation:x=>peerDays=x)!;
        check(localDays.Length==2&&localDays.Select(d=>d.Day).SequenceEqual(peerDays.Select(d=>d.Day))&&
            Math.Abs(localDays.Average(d=>d.SquaredError)-localFit.ValidationLoss)<.00000001m,
            "adaptive validation captures exactly the matured common day-balanced loss");
        var localCandidate=new NativeSourceCandidate(0,localFit,localDays.Select(d=>d with {SquaredError=4m}).ToArray());
        var stable=new NativeSourceCandidate(4,peerFit,peerDays.Select(d=>d with {SquaredError=2m}).ToArray());
        var unstable=stable with {Validation=new[]{peerDays[0] with {SquaredError=0m},peerDays[1] with {SquaredError=5m}}};
        check(NativeComplementarySources.SelectAdaptive(new[]{localCandidate,stable}).Mask==4,
            "paired consistent earlier improvement admits an adaptive peer model");
        check(NativeComplementarySources.SelectAdaptive(new[]{localCandidate,unstable}).Mask==0,
            "single-day improvement cannot conceal adverse paired day under the one-SE heuristic");
        check(NativeComplementarySources.SelectAdaptive(new[]{localCandidate,stable with {Mask=7},stable}).Mask==4,
            "equal adaptive gains prefer fewer feature blocks regardless of enumeration order");
        bool unpaired=false;
        try{NativeComplementarySources.SelectAdaptive(new[]{localCandidate,stable with
            {Validation=stable.Validation.Reverse().ToArray()}});}
        catch(ArgumentException){unpaired=true;}
        check(unpaired,"adaptive source selection refuses nonaligned validation days");
        var future=rows[0] with {At=at-1,AvailableAt=at,Outcome=10000m};
        var unchanged=NativeComplementarySources.Estimate(rows.Append(future),target,at,7)!;
        check(System.Text.Json.JsonSerializer.Serialize(unchanged)==System.Text.Json.JsonSerializer.Serialize(richer),
            "complementary predictor excludes equal-clock and future outcomes before fitting");
        check(NativeComplementarySources.Estimate(rows.Take(18),target,at,7) is null,
            "thin source history cannot fabricate chronological residual support");
        bool duplicate=false;
        try{NativeComplementarySources.Estimate(rows.Append(rows[0]),target,at,7);}
        catch(ArgumentException){duplicate=true;}
        check(duplicate,"duplicate source state cannot increase effective support");
        var series=Enumerable.Range(0,9).Select(s=>new NativeSourceSeries("S"+s,"CLASS"+(s/3),
            Enumerable.Range(0,150).Select(i=>
            {
                long close=day+i*3_600_000L;decimal open=100m+i*.01m;
                decimal move=((i*3+s*5)%11-5)*.02m;
                return new NativeClosedMarketBar(close-3_600_000L,close,open,open+Math.Max(0m,move)+.1m,
                    open+Math.Min(0m,move)-.1m,open+move,100+i%7*10);
            }).ToArray())).ToArray();
        long clock=series[0].Bars[^2].CloseAt+1;
        var observed=NativeComplementarySources.Observations(series,"S0",clock,1);
        check(observed is {Rows.Length:>30}&&observed.Value.Rows.All(r=>r.AvailableAt<clock),
            "complementary sources align local and classified peers before completed labels");
        var replaced=series.Select(s=>s with {Bars=s.Bars.Select(b=>b.CloseAt>=clock?b with {Close=999m}:b).ToArray()}).ToArray();
        var after=NativeComplementarySources.Observations(replaced,"S0",clock,1);
        check(observed.HasValue&&after.HasValue&&observed.Value.Target.SequenceEqual(after.Value.Target)&&
            observed.Value.Range==after.Value.Range&&System.Text.Json.JsonSerializer.Serialize(observed.Value.Rows)==
                System.Text.Json.JsonSerializer.Serialize(after.Value.Rows),
            "unobserved future bars cannot alter peer features or training paths");
        check(NativeComplementarySources.Observations(series.Select(s=>s with {AssetClass=null}).ToArray(),"S0",clock,1) is null,
            "missing official class never becomes an invented peer relationship");
        // Real closed-hour labels and aligned half-hour source. The second
        // half-hour imbalance is a synthetic known relation to the next H1 move.
        const long hour=3600000L;long start=20*day;
        var hourly=new List<NativeWitnessedBar>();var half=new List<NativeWitnessedBar>();
        var random=new Random(1729);decimal open=1000m;int previous=1;
        for(int i=0;i<96;i++)
        {
            int signal=random.Next(2)==0?-1:1;
            long t=start+i*hour;decimal close=open+previous;
            decimal middle=close-signal;
            // Each H1 bar is consistent with the two M30 bars.
            var a=new NativeClosedMarketBar(t,t+hour/2,open,open+5m,open-5m,middle,10+i);
            var b=new NativeClosedMarketBar(t+hour/2,t+hour,middle,middle+2m,middle-2m,close,10+i);
            half.Add(new(a,a.CloseAt));half.Add(new(b,b.CloseAt));
            var h=new NativeClosedMarketBar(t,t+hour,open,Math.Max(a.High,b.High),Math.Min(a.Low,b.Low),close,20+2*i);
            hourly.Add(new(h,h.CloseAt));open=close;previous=signal;
        }
        long decision=hourly[^1].Bar.CloseAt+15000L;
        var nativeSeries=new[]{new NativeTimeframeSourceSeries("EURUSD",NativeBarTimeframe.H1,hourly.ToArray()),
            new NativeTimeframeSourceSeries("EURUSD",NativeBarTimeframe.M30,half.ToArray())};
        var chosen=NativeComplementaryTimeframes.Predict(nativeSeries,decision).Single();
        check(chosen.SelectedTimeframes.SequenceEqual(new[]{NativeBarTimeframe.M30})&&chosen.SelectedLoss<chosen.BaselineLoss&&
            chosen.Through<decision,"independent M30 source improves paired H1 labels using the shared orthogonal model");
        var noAux=NativeComplementaryTimeframes.Predict(nativeSeries[..1],decision).Single();
        check(noAux.SelectedMask==0&&noAux.SelectedTimeframes.Length==0,"missing auxiliary source keeps the H1 control, never invents features");
        var invalid=nativeSeries[1] with {Bars=half.Append(new NativeWitnessedBar(half[^1].Bar with {OpenAt=decision,CloseAt=decision+hour/2},decision+hour/2)).ToArray()};
        check(NativeComplementaryTimeframes.Predict(new[]{nativeSeries[0],invalid},decision).Single().SelectedMask==0,
            "future-containing lane cannot influence the paired predictor");
        var reversed=NativeComplementaryTimeframes.Predict(nativeSeries.Reverse().ToArray(),decision).Single();
        check(reversed.SelectedLoss==chosen.SelectedLoss&&reversed.MeanPriceChange==chosen.MeanPriceChange&&
            reversed.SelectedTimeframes.SequenceEqual(chosen.SelectedTimeframes),"reconstructed source order does not alter paired prediction");
        var snapshot=new NativeRecoverySnapshot("SYNTHETIC","EUR",decision,300m,300m,0m,300m,0m,
            Array.Empty<NativeRecoveryPosition>(),Array.Empty<NativeRecoveryPending>(),Array.Empty<NativeRecoveryOrder>(),
            Array.Empty<NativeRecoveryDeal>(),Array.Empty<NativeRecoverySettlement>(),Array.Empty<NativeRecoveryCashflow>());
        var informationOnly=NativeAutonomousEconomicContext.Rebuild(snapshot,new(decision,Array.Empty<Ucp1MarketFrame>()){InformationalTimeframes=nativeSeries});
        check(informationOnly.ComplementaryTimeframePredictions?.Single().SelectedMask==chosen.SelectedMask&&informationOnly.Candidates.Length==0&&!informationOnly.OrdersEnabled,
            "operational Core consumes complementary prices without any executable quote");
        var anchor=hourly[^1].Bar;decimal quote=anchor.Close;
        var market0=Cpe1IntegratedEconomicChecks.Frame(decision-300000L,decision,quote,false).Markets[0];
        NativeBarWindow Context(NativeBarRequirement req)
        {
            long width=NativeClosedMarketContext.Duration(req.Timeframe),end=(decision-1)/width*width;
            var bars=Enumerable.Range(0,req.Count).Select(i=>new NativeClosedMarketBar(end-(req.Count-i)*width,
                end-(req.Count-i-1)*width,quote-req.Count+i,quote-req.Count+i+2m,quote-req.Count+i-1m,
                quote-req.Count+i+1m,10+i)).ToArray();
            if(req.Timeframe==NativeBarTimeframe.H1)
            {
                // Preserve positive activity vote while binding exact last native H1 bar.
                bars=hourly.TakeLast(req.Count).Select(x=>x.Bar).ToArray();
            }
            return new(req.Timeframe,req.Count,end,decision,"SYNTHETIC",NativeBarStatus.Ready,bars);
        }
        var context=new NativeBarContext(decision,NativeClosedMarketContext.CoverageWindows.Select(Context).ToArray());
        var market1=market0 with {ClosedBars=context,M5=context.For(NativeBarTimeframe.M5).Bars,
            M15=context.For(NativeBarTimeframe.M15).Bars,EurTickSize=.01m};
        var plain=NativeAutonomousEconomicContext.Rebuild(snapshot,new(decision,new[]{market1}));
        var consumed=NativeAutonomousEconomicContext.Rebuild(snapshot,new(decision,new[]{market1}){InformationalTimeframes=nativeSeries});
        var oldActivity=plain.Candidates.Where(c=>c.Family==NativeEconomicMechanisms.Activity).ToArray();
        var newActivity=consumed.Candidates.Where(c=>c.Family==NativeEconomicMechanisms.Activity).ToArray();
        check(oldActivity.Length>0&&(newActivity.Length==0||newActivity.All(c=>c.ConditionalPriceSource=="PAIRED_MULTIFRAME_AMPLITUDE"))&&
            (newActivity.Length==0||newActivity[0].Target!=oldActivity[0].Target)&&
            !consumed.OrdersEnabled&&consumed.Candidates.All(c=>c.ConditionalNetLowerAfterFundingCeilingEur is null),
            "selected complementary model reaches actual common Activity geometry while unknown funding stays unknown");
        var zeroMarket=market1 with{Contract=market1.Contract with{ObservedAtUtcMs=decision,
            OriginalBrokerAuthenticated=false,SwapCalculationType=0,LongSwap=0m,ShortSwap=0m}};
        var zeroFunding=NativeCurrentZeroTariffFunding.Attach(zeroMarket,snapshot,decision,0m);
        var money=NativeAutonomousEconomicContext.Rebuild(snapshot,new(decision,new[]{zeroFunding}){InformationalTimeframes=nativeSeries});
        check(money.Candidates.Any(c=>c.ConditionalGrossLowerEur.HasValue&&c.ConditionalNetLowerAfterFundingCeilingEur.HasValue&&
            c.FundingDebitCeilingEur==0m&&c.ConditionalFundingScenarioId==zeroFunding.NativeCurrentFundingScenarioId)&&
            !money.OrdersEnabled&&!money.RestartGate!.CanConsiderNewExposure,
            "actual native conditional monetary candidate consumer distinguishes current zero tariff scenario from actual authority");
        // Use the actual report, not a second arithmetic-only consumer.
        // Price support and executable gross survive unknown carry; NET
        // does not. Reuse exactly the same geometry and price path samples.
        var supported=money.Candidates.Where(c=>c.ConditionalExecutableFxMapping is not null).ToArray();
        check(supported.Length>0,"operational signed FX projection actually reaches supported candidates");
        foreach(var c in supported)
        {
            var mapped=c.ConditionalExecutableFxMapping!;
            var unfunded=consumed.Candidates.Single(x=>x.Identity==c.Identity);
            check(c.ConditionalExecutableGrossLowerEur is decimal gross&&
                c.ConditionalNetLowerAfterFundingCeilingEur is decimal net&&
                gross==net+mapped.SeparateFeesEur+c.FundingDebitCeilingEur!.Value&&
                c.ConditionalGrossLowerEur.HasValue&&
                mapped.ExecutableNetLowerEur==net&&
                unfunded.ConditionalGrossLowerEur==c.ConditionalGrossLowerEur&&
                unfunded.ConditionalExecutableGrossLowerEur==c.ConditionalExecutableGrossLowerEur&&
                unfunded.ConditionalNetLowerAfterFundingCeilingEur is null&&unfunded.ConditionalExecutableFxMapping is null,
                "same operational paths separate price proxy, executable gross, funding-qualified net");
        }
        var actualExitSlip=zeroFunding.Quote.LiquidationSlippagePerSide??zeroFunding.SlippagePerSideQuote;
        var wider=zeroFunding with{Quote=zeroFunding.Quote with{LiquidationSlippagePerSide=actualExitSlip+.01m}};
        var widerReport=NativeAutonomousEconomicContext.Rebuild(snapshot,new(decision,new[]{wider}){InformationalTimeframes=nativeSeries});
        var matched=supported.Select(c=>(Before:c,After:widerReport.Candidates.SingleOrDefault(x=>x.Identity==c.Identity)))
            .Where(x=>x.After?.ConditionalExecutableFxMapping is not null).ToArray();
        check(matched.Length>0&&matched.All(x=>x.After!.ImmediateRoundTripEur<x.Before.ImmediateRoundTripEur&&
            x.After.ConditionalExecutableFxMapping!.PriceDragQuote>x.Before.ConditionalExecutableFxMapping!.PriceDragQuote&&
            x.After.ConditionalGrossLowerEur==x.Before.ConditionalGrossLowerEur)&&!widerReport.OrdersEnabled,
            "actual liquidation slippage changes executable monetary value, not informational price proxy");
        // Same operational consumer: a real one-hour held offer must not be
        // displaced by a hypothetical four-hour zero tariff.
        var position=new NativeRecoveryPosition("P",zeroMarket.Symbol,1,zeroMarket.Contract.MinimumUnits,decision-hour,
            quote,0m,1m,quote-10m,quote+10m,"","");
        var heldAccount=snapshot with {Positions=new[]{position}};
        var realOffer=new NativeFundingOfferEvidence(zeroMarket.Symbol,1,position.Units,decision,position.EntryAt,
            decision+300000L,decision+hour,.25m,new string('a',64))
            {PositionId=position.Id,EconomicOpenedAt=position.EntryAt,CoveredFromExclusive=decision};
        var combined=NativeCurrentZeroTariffFunding.Attach(zeroMarket with{FundingOffers=new[]{realOffer}},heldAccount,decision,0m);
        check(combined.FundingOffers!.Contains(realOffer)&&combined.NativeCurrentFundingScenarioId is not null,
            "current tariff scenario coexists with distinct authentic offer without replacement");
        var near=NativePortfolioFunding.OperationalOfferDebit(combined,1,position.Units,decision,decision+hour,position.Id,position.EntryAt);
        var far=NativePortfolioFunding.OperationalOfferDebit(combined,1,position.Units,decision,decision+4*hour,position.Id,position.EntryAt);
        check(near.Debit==.25m&&near.ScenarioId is null&&far.Debit==0m&&far.ScenarioId==combined.NativeCurrentFundingScenarioId,
            "operational held funding prioritizes authentic authority for each horizon and labels only conditional fallback");
        var heldMoney=NativeAutonomousEconomicContext.Rebuild(heldAccount,new(decision,new[]{combined}){InformationalTimeframes=nativeSeries});
        var hv=heldMoney.Positions.Single();
        check(hv.ConditionalHeldHorizons is {Length:2} horizons&&
            horizons[0].FundingDebitCeilingEur==.25m&&horizons[0].OperationalFundingScenarioId is null&&
            horizons[1].FundingDebitCeilingEur==0m&&horizons[1].OperationalFundingScenarioId==combined.NativeCurrentFundingScenarioId&&
            hv.ConditionalHeldFundingScenarioId==combined.NativeCurrentFundingScenarioId&&!heldMoney.OrdersEnabled,
            "actual held report preserves horizon-specific funding authority while retaining observation-only protection");
        // Reproduce the actual dependency: only the Held lane is supplied,
        // new-entry margin and candidates are absent. Existing horizons must
        // retain exactly the same per-position monetary and funding evidence.
        var heldFrame=combined with{Quote=combined.Quote with{MarginPerUnit=0m}};
        var noOpening=new Ucp1Frame(decision,Array.Empty<Ucp1MarketFrame>()){InformationalTimeframes=nativeSeries};
        var heldWithoutOpening=NativeAutonomousEconomicContext.Rebuild(heldAccount,noOpening,heldManagementMarkets:new[]{heldFrame});
        check(heldWithoutOpening.Candidates.Length==0&&heldWithoutOpening.Markets==0&&!heldWithoutOpening.OrdersEnabled&&
            System.Text.Json.JsonSerializer.Serialize(heldWithoutOpening.Positions.Single())==System.Text.Json.JsonSerializer.Serialize(hv),
            "existing position consumes identical actual Held horizon logic with no new opening or capital authority");
        var marksOnly=NativeAutonomousEconomicContext.Rebuild(heldAccount,noOpening with{ConditionalHoldingValuations=new[]{heldFrame.Quote}});
        check(marksOnly.Positions.Single().ConditionalHeldHorizons is null&&!marksOnly.OrdersEnabled,
            "mark without management authority does not become Held action evidence");
        // Actual native report consumes trade-side protection without a
        // full mark, FX, margin or a forecast; direction and close permission
        // remain distinct. No order or released capital is implied.
        foreach(int side in new[]{1,-1})
        {
            var p=position with{Side=side,StopLoss=quote};
            var a=heldAccount with{Positions=new[]{p}};
            var touch=new NativeHeldTradeSideObservation(p.Id,p.Symbol,side,decision,
                side==1?quote-1m:null,side==1?decision-1:-1L,side==1,
                side==-1?quote+1m:null,side==-1?decision-1:-1L,side==-1,true);
            var report=NativeAutonomousEconomicContext.Rebuild(a,noOpening,heldTradeSides:new[]{touch});
            check(report.Candidates.Length==0&&!report.OrdersEnabled&&report.Positions.Single().ConditionalHeldHorizons is null&&
                report.Positions.Single().ConditionalHeldDecision=="CLOSE"&&
                report.Positions.Single().TradeSideProtection is {RequiredSideKnown:true,StopReached:true,
                    ClosePermitted:true,ExecutionCertified:false,CapitalReleased:false,OrdersEnabled:false},
                "native directional stop reaches actual Held protection without monetary/opening authority "+side);
            var closedMarketReview=NativeAutonomousEconomicContext.Rebuild(a,noOpening,heldTradeSides:new[]{touch with{ClosePermitted=false}});
            check(closedMarketReview.Positions.Single().ConditionalHeldDecision=="WAIT"&&
                closedMarketReview.Positions.Single().TradeSideProtection is {StopReached:true,ClosePermitted:false},
                "observed native stop does not authorize closed-market liquidation "+side);
            var stale=side==1?touch with{BidAt=decision-30001}:touch with{AskAt=decision-30001};
            var refused=NativeAutonomousEconomicContext.Rebuild(a,noOpening,heldTradeSides:new[]{stale});
            check(refused.Positions.Single().ConditionalHeldDecision is null&&
                refused.Positions.Single().TradeSideProtection is {RequiredSideKnown:false,StopReached:null},
                "native stale required side cannot trigger protection "+side);
        }
        bool unheldProtectionRejected=false;
        try{NativeAutonomousEconomicContext.Rebuild(snapshot,noOpening,heldTradeSides:new[]{
            new NativeHeldTradeSideObservation(position.Id,position.Symbol,1,decision,quote,decision,true,null,-1,false,true)});}
        catch(ArgumentException){unheldProtectionRejected=true;}
        check(unheldProtectionRejected,"native protection observation requires the actual Held identity");
        bool unheldRejected=false;
        try{NativeAutonomousEconomicContext.Rebuild(snapshot,noOpening,heldManagementMarkets:new[]{heldFrame});}
        catch(ArgumentException){unheldRejected=true;}
        check(unheldRejected,"Held-only context cannot introduce an unheld symbol");
        bool overlappingRejected=false;
        try{NativeAutonomousEconomicContext.Rebuild(heldAccount,noOpening with{Markets=new[]{combined}},heldManagementMarkets:new[]{heldFrame});}
        catch(ArgumentException){overlappingRejected=true;}
        check(overlappingRejected,"conflicting opening and Held-only context cannot coexist for the same symbol");
        check(near.AuthenticReason=="SUPPORTED"&&near.SelectedSourceSha256==realOffer.SourceSha256&&
            far.AuthenticReason=="REQUESTED_HORIZON_NOT_COVERED"&&far.ConditionalReason=="SUPPORTED"&&
            far.SelectedSourceSha256 is {Length:64}&&!far.AuthenticConflict,
            "funding fallback preserves exact source and authentic horizon refusal");
        var duplicateOffer=combined with{FundingOffers=combined.FundingOffers!.Append(realOffer with{SourceSha256=new string('b',64)}).ToArray()};
        var conflict=NativePortfolioFunding.OperationalOfferDebit(duplicateOffer,1,position.Units,decision,decision+hour,position.Id,position.EntryAt);
        check(conflict.AuthenticReason=="NONUNIQUE"&&conflict.AuthenticConflict&&conflict.Debit is null&&conflict.ScenarioId is null,
            "ambiguous authentic position offer cannot be masked by conditional tariff");
        var conflictHeld=NativeAutonomousEconomicContext.Rebuild(heldAccount,new(decision,new[]{duplicateOffer}){InformationalTimeframes=nativeSeries}).Positions.Single();
        check(conflictHeld.ConditionalHeldHorizons is {Length:2} conflictingHorizons&&
            conflictingHorizons[0].OperationalFundingAuthority is {AuthenticConflict:true,AuthenticReason:"NONUNIQUE",Debit:null}&&
            conflictingHorizons[1].OperationalFundingAuthority is {AuthenticConflict:false,AuthenticReason:"REQUESTED_HORIZON_NOT_COVERED",Debit:0m},
            "actual Held report distinguishes contradictory near authority from insufficient far authority");
        var badHeld=combined with{FundingOffers=combined.FundingOffers!.Where(f=>f!=realOffer)
            .Append(realOffer with{EconomicOpenedAt=null}).ToArray()};
        check(NativePortfolioFunding.OperationalOfferDebit(badHeld,1,position.Units,decision,decision+hour,position.Id,position.EntryAt)
            is {AuthenticConflict:true,AuthenticReason:"INVALID_OFFER_DOMAIN",Debit:null},
            "malformed held identity does not become an authentic absence");
        var opening=realOffer with{PositionId=null,EconomicOpenedAt=decision,EffectiveFrom=decision};
        var legacy=opening with{EconomicOpenedAt=null,CoveredFromExclusive=null};
        var mixed=combined with{FundingOffers=combined.FundingOffers!.Concat(new[]{opening,legacy}).ToArray()};
        var entryConflict=NativePortfolioFunding.OperationalOfferDebit(mixed,1,position.Units,decision,decision+hour);
        check(entryConflict is {AuthenticConflict:true,AuthenticReason:"MIXED_OFFER_DOMAINS",Debit:null},
            "mixed authentic entry domains do not become conditional authority");
        var absent=NativePortfolioFunding.OperationalOfferDebit(zeroFunding,1,zeroMarket.Contract.MinimumUnits,decision,decision+hour);
        check(absent is {AuthenticReason:"NO_SOURCE_OFFER",ConditionalReason:"SUPPORTED",AuthenticConflict:false,Debit:0m},
            "missing authentic domain is distinct from invalid evidence");
        var closed=NativeComplementarySources.ClosedSeries(series,clock);
        var market=Cpe1IntegratedEconomicChecks.Frame(clock-300_000L,clock,100m,false).Markets[0]
            with {Symbol="S0",ClosedBars=new(clock,Array.Empty<NativeBarWindow>())};
        var first=NativeComplementarySources.Forecast(market,new(clock,new[]{market}){ContextualH1Sources=closed},clock,7);
        var next=market with {ClosedBars=new(clock+1000,Array.Empty<NativeBarWindow>())};
        check(first is not null&&ReferenceEquals(first,NativeComplementarySources.Forecast(next,
            new(clock+1000,new[]{next}){ContextualH1Sources=closed},clock+1000,7)),
            "identical immutable information context reuses predictions without caching prices or capital");
        check(NativeComplementarySources.Forecast(market,new(clock,new[]{market}){ContextualH1Sources=series},clock,7) is null,
            "a future-containing informational frame is rejected before any cached prediction");
    }
}
