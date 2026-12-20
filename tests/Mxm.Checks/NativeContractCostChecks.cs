using Mxm.Core;
using System;

static class NativeContractCostChecks
{
    public static void Run(Action<bool,string> check)
    {
        var terms=new NativeObservedContractTerms(
            "EURJPY","JPY",1793765701009L,
            1000m,1000m,100000m,100000m,
            2,300000000L,1,0L,"USD",0,
            0,-0.37m,-1.08m,2,24,1320,3,false,0);
        // Fixed rates and prices are ILLUSTRATIVE. The broker tariff
        // 3 USD/lot per side is authenticated CMA1, not the hypothetical FX.
        var context=new NativeMarketCostContext(2000,161m,161.02m,
            .006m,.006m,.9m,null,33.33m,1000m,.0005m);
        var priced=NativeBrokerContractCosts.Quote(terms,context);
        var currentTerms=terms with{OriginalBrokerAuthenticated=false};
        var openingCurrent=NativeBrokerContractCosts.QuoteCurrentAlgoBothDirections(currentTerms,context).Quote;
        var monetaryOnly=NativeBrokerContractCosts.QuoteCurrentAlgoHeldBothDirections(currentTerms,context with{MarginRequirementEur=0m});
        check(monetaryOnly==(openingCurrent with{MarginPerUnit=0m}),
            "held-only quote preserves exact money operands without new-entry margin");
        bool openingMarginRejected=false;
        try{NativeBrokerContractCosts.QuoteCurrentAlgoBothDirections(currentTerms,context with{MarginRequirementEur=0m});}
        catch(ArgumentException){openingMarginRejected=true;}
        check(openingMarginRejected,"missing opening margin still refuses ordinary opening quote");
        bool heldRouteRejected=false;
        try{NativeBrokerContractCosts.QuoteCurrentAlgoHeldBothDirections(currentTerms,context with{MarginRequirementEur=0m,UsdToEur=0m});}
        catch(ArgumentException){heldRouteRejected=true;}
        check(heldRouteRejected,"held-only route cannot invent missing commission FX");
        check(priced.OneSideCommissionEur==.027m &&
            priced.Quote.ExitFeePerUnit==.000027m &&
            priced.Quote.ExitFeeFloor==0m,
            "original CMA1 USD-per-lot exact fee at fixed modeled USD/EUR route");
        check(priced.SpreadRoundTripEur==.12m &&
            priced.SlippageRoundTripEur==.006m &&
            priced.Quote.EurCredit==.006m &&
            !priced.HistoricalExecutionCertified,
            "bid-ask and slippage separated; no historical tariff certificate");
        var route=new[] {
            new NativeOriginalFxHop("USDJPY","USD","JPY",2000,150m,150.02m,true),
            new NativeOriginalFxHop("EURUSD","EUR","USD",2000,1.10m,1.1002m,true)
        };
        var originalMark=new NativeOriginalOpenApiMarketMark(2000,"EURJPY",161m,161.02m,
            1m,1m,.9m,33.33m,.0005m,terms,null,route);
        var routed=NativeOriginalOpenApiProductAdapter.Convert(
            new NativeOriginalOpenApiTape("SYNTHETIC_ROUTE_ADAPTER_ONLY",
                Array.Empty<NativeHistoricalBars>(),new[]{originalMark}));
        var expected=NativeBrokerContractCosts.ComposeCausalQuoteToEur("JPY",2000,route);
        check(routed.Quotes[0].Quote.EurCredit==expected.CreditToEur &&
              routed.Quotes[0].Quote.EurDebit==expected.DebitToEur,
            "native original adapter prices JPY from explicit causal route instead of supplied placeholder rates");
        var stressed=new NativeProductAdverseBook();
        const string stressHash="bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var stressQuote=new LedgerQuote("EURJPY",1000,161m,161.02m,.006m,.006m,0,0,.301m);
        var intent=new LedgerEvent("stress-request",1000,"REQUEST_OPEN","stress-open","EURJPY",1,
            1000,0,0,.301m,0,0,0,1000,"SYNTHETIC_MARGIN_RECHECK",stressHash,new[]{stressQuote});
        stressed.Apply(intent);
        stressed.Apply(intent with {EventId="stress-fill",At=2000,Kind="OPEN_FILL",
            ExecutionPrice=161.02m,Quotes=new[]{stressQuote with {At=2000}}});
        check(!stressed.Complete && stressed.Summary is null &&
              stressed.FailureKind=="UNFINANCEABLE_OPEN_AT_STRESSED_MARK" &&
              stressed.FailureAt==2000 && stressed.FailureEventKind=="OPEN_FILL",
            "adverse funding failure has its own classification and no invented completed NET");
        var restoredStress=NativeProductAdverseBook.Restore(stressed.Export());
        check(restoredStress.FailureKind==stressed.FailureKind && restoredStress.FailureAt==2000,
            "adverse failure classification survives the existing checkpoint");
        var source=new NativeFundedLedger(1000);
        const string hash="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        LedgerEvent E(string id,long at,string kind,decimal price=0,LedgerQuote[]? quotes=null,decimal fee=.027m)=>
            new(id,at,kind,"contract-test","EURJPY",1,1000m,price,fee,.03333m,
                .0005m,0,0,1000,"SYNTHETIC_NATIVE_LEDGER",hash,
                quotes??Array.Empty<LedgerQuote>());
        source.Apply(E("open-request",1000,"REQUEST_OPEN"));
        source.Apply(E("open-fill",2000,"OPEN_FILL",161.0205m,new[]{priced.Quote}));
        var afterOpen=source.Summary();
        check(afterOpen.OpenPositions==1 &&
            afterOpen.CashEur==299.973m && afterOpen.UsedMarginEur==33.33m,
            "one native EUR300 ledger applies authentic rate as conditional fee");
        var exitQuote=NativeBrokerContractCosts.Quote(terms,context with {
            AtUtcMs=4000,Bid=161.10m,Ask=161.12m});
        source.Apply(E("close-request",3000,"REQUEST_CLOSE"));
        source.Apply(E("close-fill",4000,"CLOSE_FILL",161.0995m,
            new[]{exitQuote.Quote}));
        var closed=source.ClosedFragments();
        check(source.Summary().CompleteRoundTrips==1 &&
            closed.Length==1 && closed[0].CommissionsEur==.054m &&
            closed[0].SpreadEur==.12m && closed[0].SlippageEur==.006m &&
            closed[0].NetEur==.420m &&
            source.Summary().CashEur==300.420m,
            "existing ledger posts commission spread and slippage exactly once");
        var restored=NativeFundedLedger.Restore(source.Checkpoint());
        check(restored.Summary()==source.Summary() &&
            restored.ClosedFragments()[0]==closed[0],
            "native restart accounting agrees without parallel cost ledger");

        long wed= new DateTimeOffset(2026,11,4,21,50,0,TimeSpan.Zero)
            .ToUnixTimeMilliseconds();
        decimal? swap=NativeBrokerContractCosts.SignedFinancing(
            terms,wed,wed+20*60000L,1,1000m,.006m,.006m);
        check(swap==-.0666m,
            "real CMA1 Wednesday 22UTC triple pips charged, not UTC midnight");
        check(NativeBrokerContractCosts.SignedFinancing(
            terms,wed,wed+5*60000L,1,1000m,.006m,.006m)==0m,
            "known intraday exposure before rollover has zero financing");
        check(NativeBrokerContractCosts.SignedFinancing(
            terms with {SkipSwapPeriods=null},wed,wed+20*60000L,1,
            1000m,.006m,.006m)==null,
            "unknown rollover skip cannot be assumed zero");
        var sharedQuote=new NativeObservedRolloverQuote(null,new NativeOriginalFxRate(.006m,.006m,Array.Empty<string>()));
        var shared=NativeBrokerContractCosts.ObservedDailySwapEur(terms,wed,wed+20*60000L,1,1000m,false,0,18,2,_=>sharedQuote,null,SwapAccrualRounding.PerChargeMoneyDigits);
        check(shared==swap,"legacy fixed FX and dated native settlement share identical unrounded PIPS arithmetic");
        check(NativeBrokerContractCosts.SignedFinancing(terms with {SkipSwapPeriods=1},wed,wed+20*60000L,1,1000m,.006m,.006m)==0m,
            "legacy projection shares the common skip clock");
        var percentage=terms with { SwapCalculationType=1,LongSwap=-3.65m,ShortSwap=3.65m,
            MinimumUnits=1m,VolumeStepUnits=1m };
        var rolloverQuote=new NativeObservedRolloverQuote(100m,new NativeOriginalFxRate(.9m,1m,new[]{"EURUSD"}));
        var wedCharge=wed+10*60_000L;
        decimal? Dated(NativeObservedContractTerms c,int side,NativeObservedRolloverQuote q,int? digits=2)
            =>NativeBrokerContractCosts.ObservedDailySwapEur(c,wed,wedCharge,side,10m,false,0,digits,2,
                at=>at==wedCharge?q:throw new InvalidOperationException("UNEXPECTED_CHARGE_CLOCK"),null,SwapAccrualRounding.PerChargeMoneyDigits);
        check(Dated(percentage,1,rolloverQuote)==-.30m&&Dated(percentage,-1,rolloverQuote)==.27m,
            "official annual percentage rollover uses charge bid and directional EUR conversion before daily rounding");
        check(Dated(percentage,1,rolloverQuote with {Bid=null}) is null&&
            Dated(percentage,1,rolloverQuote with {QuoteToEur=null}) is null&&
            Dated(percentage,1,rolloverQuote,null) is null&&
            Dated(percentage with {ObservedAtUtcMs=wed+1L},1,rolloverQuote) is null,
            "a missing charge mark, EUR route or source precision and a future snapshot cannot price a debit");
        var points=percentage with {SwapCalculationType=2,TripleSwapWeekday=0,LongSwap=-.15m};
        check(Dated(points,1,rolloverQuote with {Bid=null})==-.02m&&
            Dated(percentage with {SkipSwapPeriods=1},1,new(null,null))==0m,
            "explicit no-tripling points use price digits and half-up rounding; a witnessed skip requires no rate");
        // Independent literal oracle: Wed exempt, Thu charge, Fri charge,
        // weekend excluded. A new accounting window is not a new position.
        const long day=86_400_000L;
        var skipTerms=points with {SkipSwapPeriods=1,LongSwap=-1m,ShortSwap=1m,TripleSwapWeekday=0};
        var expectedClocks=new[]{wedCharge+day,wedCharge+2*day,wedCharge+5*day};
        var fullClocks=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(skipTerms,wed,wedCharge+5*day,1,10m,false,wed);
        var secondClocks=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(skipTerms,wedCharge,wedCharge+5*day,1,10m,false,wed);
        check(fullClocks!.SequenceEqual(expectedClocks)&&secondClocks!.SequenceEqual(expectedClocks),
            "initial exemption consumed once across consecutive accounting windows and excluded weekends");
        var oldSecond=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(skipTerms,wedCharge,wedCharge+5*day,1,10m,false);
        check(oldSecond!.SequenceEqual(expectedClocks.Skip(1)),"literal regression detects prior repeated skip");
        decimal? Window(long from,long through,int side,decimal units)=>NativeBrokerContractCosts.ObservedDailySwapEur(skipTerms,from,through,side,units,false,0,2,2,_=>rolloverQuote,wed,SwapAccrualRounding.PerChargeMoneyDigits);
        check(Window(wed,wedCharge+day,1,10m)==-.1m&&Window(wedCharge+day,wedCharge+5*day,1,5m)==-.1m&&
            Window(wedCharge+day,wedCharge+5*day,-1,5m)==.10m,
            "original open binds reduced volume and signed debit/credit conversion on remaining eligible rollover days");
        check(NativeBrokerContractCosts.ObservedDailySwapChargeClocks(skipTerms with {ObservedAtUtcMs=wed+1},wedCharge,wedCharge+day,1,5m,false,wed) is null,
            "contract snapshot after economic opening cannot certify skipped periods");
        // Literal intraday oracle. Friday 02 exempt, then five charges;
        // weekend excluded, Monday two charges. REDUCE preserves opening.
        const long hour=3_600_000L;
        long friday=new DateTimeOffset(2026,11,6,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
        var intraday=skipTerms with {ObservedAtUtcMs=wed,SwapPeriodHours=4,SwapTimeUtcMinute=120,
            SwapCalculationType=2,LongSwap=-1m,ShortSwap=1m,SkipSwapPeriods=1};
        var expectedIntraday=new[]{friday+6*hour,friday+10*hour,friday+14*hour,friday+18*hour,friday+22*hour,
            friday+3*day+2*hour,friday+3*day+6*hour};
        long end=friday+3*day+6*hour,split=friday+10*hour;
        var intradayAll=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(intraday,friday,end,1,10m,false,friday);
        var intradayFirst=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(intraday,friday,split,1,10m,false,friday);
        var intradaySecond=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(intraday,split,end,1,5m,false,friday);
        check(intradayAll!.SequenceEqual(expectedIntraday)&&
            intradayFirst!.Concat(intradaySecond!).SequenceEqual(expectedIntraday),"subdaily skip/weekend/partial-volume clock conservation");
        decimal? Intraday(NativeObservedContractTerms c,long a,long b,int side,decimal units)=>
            NativeBrokerContractCosts.ObservedDailySwapEur(c,a,b,side,units,false,0,2,2,_=>rolloverQuote,friday,SwapAccrualRounding.PerChargeMoneyDigits);
        check(Intraday(intraday,friday,end,1,10m)==-.7m&&
            Intraday(intraday,friday,split,1,10m)==-.2m&&Intraday(intraday,split,end,1,5m)==-.25m&&
            Intraday(intraday,friday,end,-1,10m)==.63m,"per-charge half-up, direction and reduced units on supported intraday schedule");
        var ambiguous=intraday with {SwapTimeUtcMinute=1320};
        check(NativeBrokerContractCosts.NextScheduledSwapCharge(ambiguous,friday)==friday+2*hour&&
            NativeBrokerContractCosts.ObservedDailySwapChargeClocks(ambiguous,friday,end,1,10m,false,friday)!.SequenceEqual(expectedIntraday),
            "Track A PR-A1: 4h/22UTC resolves to modulo-period phase 02:00 (same grid as 4h/02UTC), never a fictitious no-charge window");
        check(Intraday(intraday with {SwapCalculationType=1},friday,end,1,10m) is null&&
            Intraday(intraday with {TripleSwapWeekday=5},friday,end,1,10m) is null,
            "intraday percentage and triple-slot distribution not invented");
        check(Intraday(ambiguous with {LongSwap=0m},friday,end,1,10m)==0m&&
            Intraday(ambiguous with {LongSwap=null},friday,end,1,10m) is null&&
            Intraday(ambiguous with {LongSwap=0m,SwapCalculationType=null},friday,end,1,10m) is null,
            "explicit zero in known type distinct from missing rate or type");
        var originalDefault=ambiguous with {SwapCalculationType=0,LongSwap=0m,ShortSwap=0m,
            SwapCalculationTypeAuthority="PROTO2_DECLARED_DEFAULT_PIPS_FROM_ORIGINAL_WIRE"};
        check(Intraday(originalDefault,friday,end,1,10m)==0m&&
            Intraday(originalDefault,friday,end,-1,10m)==0m&&
            Intraday(originalDefault with {LongSwap=null},friday,end,1,10m) is null,
            "original declared PIPS default plus explicit zero, not absent rate, qualifies conditional zero");
        bool badDefault=false;
        try{NativeBrokerContractCosts.Validate(originalDefault with {SwapCalculationType=1},10m);}
        catch(ArgumentException){badDefault=true;}
        check(badDefault,"declared default authority cannot attest a different calculation type");
        check(NativeBrokerContractCosts.ObservedDailySwapChargeClocks(intraday,friday,end,1,10m,true,friday) is null,
            "swap-free administrative fees must not be interpreted as standard swap zero");
        var feeFloor=terms with {PreciseRateWire=0,PreciseMinimumWire=2000000L};
        var min=NativeBrokerContractCosts.Quote(feeFloor,context);
        check(min.OneSideCommissionEur==.018m,
            "USD minimum commission overrides zero variable rate");
        bool invalid=false;
        try{_ = NativeBrokerContractCosts.Quote(terms,context with {Units=1001m});}
        catch(ArgumentException){invalid=true;}
        check(invalid,"volume step and minimum enforced prospectively");
        var conversion=NativeBrokerContractCosts.Quote(
            terms with {PnlConversionFeeBps=4},context);
        check(conversion.Quote.EurCredit==.0059976m &&
            conversion.Quote.EurDebit==.0060024m,
            "conversion fee follows signed native debit/credit rates");
        var sameAsset=terms with {QuoteAsset="EUR",PnlConversionFeeBps=4};
        var euroContext=context with {QuoteCreditToEur=1m,QuoteDebitToEur=1m};
        var euroPrice=NativeBrokerContractCosts.Quote(sameAsset,euroContext);
        var euroNoFee=NativeBrokerContractCosts.Quote(sameAsset with {PnlConversionFeeBps=0},euroContext);
        check(euroPrice==euroNoFee&&euroPrice.Quote.EurCredit==1m&&euroPrice.Quote.EurDebit==1m,
            "EUR deposit and quote identity does not incur PnL conversion fee");
        var euroAlgo=NativeBrokerContractCosts.QuoteCurrentAlgoBothDirections(sameAsset with {OriginalBrokerAuthenticated=false},euroContext);
        check(euroAlgo.Quote.EurCredit==1m&&euroAlgo.Quote.EurDebit==1m,
            "EUR identity also neutralizes PnL conversion fee in current Algo adapter");
        // Percentage-of-value tariffs are based on the actual submitted
        // side, not a universal ASK; an implicit ASK for short exits or
        // short entries would silently overcharge / distort NET.
        var equities=terms with {CommissionType=3,PreciseRateWire=5000L};
        var buyPrice=NativeBrokerContractCosts.Quote(equities,context);
        var sellPrice=NativeBrokerContractCosts.Quote(equities,context,
            executionIsBuy:false);
        check(buyPrice.OneSideCommissionEur>sellPrice.OneSideCommissionEur &&
            buyPrice.OneSideCommissionEur-sellPrice.OneSideCommissionEur==.00006m,
            "percentage commission follows the execution side bid/ask, not extra spread");
        // Synthetic prices test arithmetic only, NEVER claim these
        // specific HKD source quotes came from the original broker.
        long fxAt=1793765701009L;
        var usdToEur=NativeBrokerContractCosts.ComposeCausalQuoteToEur(
            "USD",fxAt,new[]{
                new NativeOriginalFxHop("EURUSD","EUR","USD",fxAt-1000,
                    1.08m,1.09m,true)
            });
        check(usdToEur.CreditToEur==1m/1.09m &&
            usdToEur.DebitToEur==1m/1.08m &&
            usdToEur.RouteSymbols.Length==1,
            "real BID/ASK reverse pair produces distinct signed USD to EUR rates");
        var chain=new[]{
            new NativeOriginalFxHop("USDHKD","USD","HKD",fxAt-1000,
                7.79m,7.81m,true),
            new NativeOriginalFxHop("EURUSD","EUR","USD",fxAt-1000,
                1.08m,1.09m,true)
        };
        var hkd=NativeBrokerContractCosts.ComposeCausalQuoteToEur(
            "HKD",fxAt,chain);
        check(hkd.CreditToEur==(1m/7.81m)/1.09m &&
            hkd.DebitToEur==(1m/7.79m)/1.08m &&
            hkd.DebitToEur>hkd.CreditToEur &&
            hkd.RouteSymbols.Length==2,
            "multi-hop currency route composes the causal two-sided spread");
        bool RejectFx(NativeOriginalFxHop[] hops)
        {
            try{
                _=NativeBrokerContractCosts.ComposeCausalQuoteToEur(
                    "HKD",fxAt,hops);
                return false;
            }
            catch(ArgumentException){return true;}
        }
        check(!RejectFx(chain),
            "valid synthetic route passes only when fully connected");
        check(RejectFx(new[]{chain[0]}) &&
            RejectFx(new[]{chain[0],chain[1] with {AtUtcMs=fxAt+1}}) &&
            RejectFx(new[]{chain[0] with {Bid=0m},chain[1]}) &&
            RejectFx(new[]{chain[0] with {OriginalBrokerAuthenticated=false},chain[1]}),
            "missing EUR leg, future quote, invalid bid and unauthenticated hop all rejected");
        var nativeDirect=new NativeOriginalFxHop("EURUSD.native","EUR","USD",fxAt-1,1.08m,1.09m,false);
        var nativeCross=new[]{
            new NativeOriginalFxHop("USDJPY.native","USD","JPY",fxAt-1,150m,151m,false),
            new NativeOriginalFxHop("EURJPY.native","EUR","JPY",fxAt-1,161m,162m,false)};
        var alternate=NativeCurrentFxRoutes.Resolve("USD",fxAt,nativeCross);
        check(alternate is {Length:2}&&alternate[0].Symbol=="USDJPY.native"&&alternate[1].Symbol=="EURJPY.native",
            "current native route can use official observed non-USD bridge");
        var preferred=NativeCurrentFxRoutes.Resolve("USD",fxAt,nativeCross.Append(nativeDirect));
        check(preferred is {Length:1}&&preferred[0]==nativeDirect,
            "shortest valid route chosen independently of favorable FX rate");
        var conflict=nativeDirect with{Ask=1.10m};
        check(NativeCurrentFxRoutes.Resolve("USD",fxAt,new[]{nativeDirect,conflict,nativeDirect}) is null,
            "repeated original value cannot hide same-timestamp FX conflict");
        check(NativeCurrentFxRoutes.Resolve("USD",fxAt,nativeCross.Concat(new[]{nativeDirect,conflict})) is {Length:2},
            "conflicting direct route does not suppress independently supported alternate");
        check(NativeCurrentFxRoutes.Resolve("USD",fxAt,new[]{nativeDirect with{AtUtcMs=fxAt-30001}}) is null&&
            NativeCurrentFxRoutes.Resolve("USD",fxAt,new[]{nativeDirect with{AtUtcMs=fxAt+1}}) is null&&
            NativeCurrentFxRoutes.Resolve("USD",fxAt,new[]{nativeDirect with{OriginalBrokerAuthenticated=true}}) is null&&
            NativeCurrentFxRoutes.Resolve("USD",fxAt,new[]{nativeDirect with{AtUtcMs=fxAt-30000}}) is {Length:1},
            "current route rejects stale and future marks and preserves distinct provenance");
        var rawParity=new NativeOriginalFxRate(.8m,.9m,new[]{"USDJPY","EURJPY"});
        var same=NativeFxConverterParity.Compare("USD",fxAt,fxAt,fxAt,.8d,-.9d,1d/.9d,rawParity);
        check(same.SameClock&&same.Status=="CONDITIONAL_COMPARISON"&&same.CreditDifferenceBps==0m&&
            same.SignedDebitDifferenceBps==0m&&same.ReverseDebitDifferenceBps is decimal rev&&Math.Abs(rev)<.000001m&&
            !same.NativeRateUsedForMoney&&!same.HistoricalAuthorityCertified,
            "native FX signed positive/negative and inverse diagnostic cannot certify history or alter money");
        var wrongSign=NativeFxConverterParity.Compare("USD",fxAt,fxAt,fxAt,.8d,.9d,1d/.9d,rawParity);
        check(wrongSign.NativeSignedDebit is null&&wrongSign.Status=="NATIVE_DIRECTION_UNAVAILABLE",
            "unsupported negative native conversion never becomes debit authority");
        var changedClock=NativeFxConverterParity.Compare("USD",fxAt,fxAt,fxAt+1,.8d,-.9d,1d/.9d,rawParity);
        check(changedClock.Status=="CLOCK_CHANGED"&&changedClock.CreditDifferenceBps is null&&
            changedClock.SignedDebitDifferenceBps is null&&changedClock.ReverseDebitDifferenceBps is null,
            "cross-clock native observations are not parity evidence");
        var noRoute=NativeFxConverterParity.Compare("USD",fxAt,fxAt,fxAt,double.NaN,-.9d,0d,null);
        check(noRoute.Status=="NO_RAW_ROUTE"&&noRoute.NativeCredit is null&&noRoute.NativeReverseDebit is null&&
            noRoute.RawDebit is null&&!noRoute.NativeRateUsedForMoney,"native conversion cannot fill missing raw FX authority");
        var census=new NativeFxObservationCensus();
        census.Skip("USD");census.Observe("USD",same.Status,2);
        census.Observe("USD",changedClock.Status,3);census.Observe("JPY",wrongSign.Status,4);
        census.Observe("JPY",noRoute.Status,1);census.Observe("GBP","DIAGNOSTIC_EXCEPTION",5);
        var counted=census.Snapshot();
        check(counted.Opportunities==6&&counted.Throttled==1&&counted.Sampled==5&&
            counted.Comparable==1&&counted.ClockChanged==1&&counted.NoRawRoute==1&&
            counted.DirectionUnavailable==1&&counted.DiagnosticException==1&&counted.DistinctAssets==3&&
            counted.TotalMs==15&&counted.MaximumMs==5,
            "native FX census retains all attempted and throttled observations without changing monetary authority");
        bool wrongFeeRejected=false;
        try{
            _=NativeBrokerContractCosts.Quote(
                terms with {MinimumCommissionAsset="HKD",
                    PreciseMinimumWire=2000000L},context);
        }catch(ArgumentException){wrongFeeRejected=true;}
        check(wrongFeeRejected,"missing nonUSD minimum fee currency must never be priced as USD");
        var fundedFee=NativeBrokerContractCosts.Quote(
            terms with {MinimumCommissionAsset="HKD",
                PreciseMinimumWire=2000000L},
            context with {MinimumFeeAssetToEur=hkd.DebitToEur});
        check(fundedFee.OneSideCommissionEur>0m &&
            fundedFee.Quote.ExitFeeFloor>0m,
            "existing native cost model accepts only explicit nonUSD fee route");
        check(!priced.HistoricalExecutionCertified,
            "synthetic parity never asserts actual broker-funded profit");
    }
}
