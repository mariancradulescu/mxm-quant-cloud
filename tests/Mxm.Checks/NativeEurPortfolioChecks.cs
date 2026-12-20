using Mxm.Core;
using Mxm.Cloud;
using static Cpe1IntegratedEconomicChecks;

internal static class NativeEurPortfolioChecks
{
    const long Step=300_000L;
    static readonly long Origin=new DateTimeOffset(2026,11,24,14,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    static readonly string Proof=new string('a',64);

    static Ucp1Frame OfficialShape(int slot,int symbols,long? day=null,decimal bid=100.95m,bool offer=true)
    {
        long origin=day??Origin;
        long at=origin+slot*Step;
        var frame=Frame(origin,at,bid,unknownSwap:true);
        return frame with {Markets=Enumerable.Range(0,symbols).Select(i=>
        {
            var market=Named(frame.Markets[0],"MARKET"+i);
            return market with
            {
                EurMargins=new[]{new NativeEurMarginObservation(1,1m,1m,at,Proof)},
                FundingOffers=offer?new[]{new NativeFundingOfferEvidence(market.Symbol,1,1m,at,at,at+Step,
                    at+Step,0m,Proof)}:null
            };
        }).ToArray()};
    }

    internal static void Run(Action<bool,string> check)
    {
        NativeEconomicMechanismChecks.Run(check);
        var fundingPrefix=new NativeHistoricalFundingPrefix("AUTHENTIC_LATEST_PREFIX",Origin-345600000L,Origin,
            Origin-266400000L,200m,true,true);
        check(fundingPrefix.PriceAtCharge(Origin,345600000L)==200m&&fundingPrefix.PriceAtCharge(Origin,7200000L) is null,
            "Authentic latest tick prefix can support holiday financing while preserving the tighter FX age");
        check((fundingPrefix with {LeadingTimestampComplete=false}).PriceAtCharge(Origin,345600000L) is null&&
            (fundingPrefix with {At=Origin+1}).PriceAtCharge(Origin,345600000L) is null,
            "Funding prefix rejects incomplete leading timestamps and future quotes");
        // A higher standalone payoff need not be the best funded set.
        var joint=new[]{(Symbol:"A",Net:6m,Margin:6m),(Symbol:"B",Net:4m,Margin:3m),
            (Symbol:"C",Net:4m,Margin:3m),(Symbol:"D",Net:4m,Margin:3m),
            (Symbol:"B",Net:5m,Margin:6m),(Symbol:"E",Net:-1m,Margin:1m)};
        var selected=NativeEurMonetaryAllocation.Search(joint,x=>x.Symbol,x=>x.Net,
            (item,others)=>item.Margin+others.Sum(x=>x.Margin)<=9m,8);
        check(selected.ValueEur==12m&&selected.Items.Select(x=>x.Symbol).OrderBy(x=>x)
            .SequenceEqual(new[]{"B","C","D"}),
            "Joint monetary search compares feasible sets, legal alternatives and WAIT");
        var narrow=NativeEurMonetaryAllocation.Search(joint,x=>x.Symbol,x=>x.Net,
            (item,others)=>item.Margin+others.Sum(x=>x.Margin)<=9m,1);
        check(narrow.ValueEur==10m&&selected.ValueEur>narrow.ValueEur,
            "Joint monetary beam width can change funded proxy utility; it is not a risk constraint");
        var empty=NativeEurMonetaryAllocation.Search(joint,x=>x.Symbol,x=>x.Net,(item,others)=>false,4);
        check(empty.Items.Length==0&&empty.ValueEur==0m,
            "Joint monetary search never creates an infeasible or negative value position");

        foreach(bool masked in new[]{false,true})
        {
            var grossRows=Enumerable.Range(0,240).Select(i=>
            {
                long at=Origin+i/24*86400000L+i%24*Step;
                decimal[] features=masked?new[]{(decimal)(i%7)/7m,1m,0m,(decimal)(i%2)}
                    :new[]{(decimal)(i%7)/7m,(decimal)(i%2),0m,1m};
                return new NativeCompleteSample("S"+i%3,at,at+Step,features,(i%17-8)/7m)
                    {AssetClass="C"+i%2};
            }).ToArray();
            var netRows=grossRows.Select((x,i)=>x with {OutcomeR=x.OutcomeR-(i%5+1)/100m}).ToArray();
            var gross=new NativeCompleteDistribution(grossRows,false){MaskedEconomicContext=masked};
            var net=new NativeCompleteDistribution(netRows,false){MaskedEconomicContext=masked};
            var originalGross=gross.Calibrate(grossRows);
            var originalNet=net.Calibrate(netRows);
            var raw=new NativeCompleteDistributionPair(gross,net);
            var pair=raw.Calibrate();
            var prefix=new NativeCompleteDistributionPair(gross with { Samples=grossRows[..120] },
                net with { Samples=netRows[..120] });
            _=prefix.Calibrate(Array.Empty<NativeCompleteResidual?>(),out var residuals);
            var incremental=raw.Calibrate(residuals,out _);
            check(raw.CanReuseCalibration(prefix)&&pair.Gross==incremental.Gross&&pair.Net==incremental.Net,
                $"Causal append preserves exact calibrated distributions masked={masked}");
            var earlier=grossRows[120] with {SettledAt=grossRows[0].DecisionAt};
            var changed=new NativeCompleteDistributionPair(
                gross with { Samples=grossRows[..120].Append(earlier).ToArray() },
                net with { Samples=netRows[..120].Append(earlier with {OutcomeR=netRows[120].OutcomeR}).ToArray() });
            check(!changed.CanReuseCalibration(prefix),
                $"Overlapping newly available observations require full recalibration masked={masked}");
            check(pair.Gross.BiasR==originalGross.BiasR&&pair.Gross.UncertaintyR==originalGross.UncertaintyR&&
                pair.Net.BiasR==originalNet.BiasR&&pair.Net.UncertaintyR==originalNet.UncertaintyR,
                $"Paired calibration exact decimal parity masked={masked}");
            foreach(int index in new[]{0,47,95,120,239})
            {
                var row=grossRows[index];
                foreach(long clock in new[]{row.SettledAt,row.SettledAt+1,grossRows[^1].SettledAt+1})
                {
                    var g=originalGross.Predict(row.Features,clock,3.17m,out _,row.Symbol,row.AssetClass);
                    var n=originalNet.Predict(row.Features,clock,3.17m,out var oldRange,row.Symbol,row.AssetClass);
                    var both=pair.Predict(row.Features,clock,3.17m,out var newRange,row.Symbol,row.AssetClass);
                    check(g==both.Gross&&n==both.Net&&oldRange==newRange,
                        $"Paired prediction and return range exact parity {masked}/{index}/{clock}");
                }
            }
        }
        // Include exact ties, overfull days, varied day counts and input permutations.
        foreach(int size in new[]{0,1,47,48,49,127,1024})
        foreach(int days in new[]{1,4,9,64})
        {
            var rows=Enumerable.Range(0,size).Select(i=>
            {
                long at=(i%days)*86400000L+(i%3);
                var sample=new NativeCompleteSample("S"+(i%4),at,at+1,new[]{0m,1m},i);
                return (sample,distance:(decimal)(i%5),index:i);
            }).Reverse().Select((row,index)=>(row.sample,row.distance,index)).ToArray();
            var counts=new Dictionary<long,int>();
            var expected=rows.OrderBy(x=>x.distance).ThenBy(x=>x.sample.DecisionAt)
                .ThenBy(x=>x.sample.Symbol,StringComparer.Ordinal).Where(x=>
                {
                    long day=x.sample.DecisionAt/86400000L;
                    int count=counts.GetValueOrDefault(day);
                    counts[day]=count+1;
                    return count<8;
                }).Take(48).Select(x=>x.index).ToArray();
            check(expected.SequenceEqual(NativeCompleteDistribution.SelectBoundedNeighbors(rows).Select(x=>x.index)),
                $"Bounded contextual selection preserves exact stable ordered identities: {size}/{days}");
        }
        check(NativeExecutableEconomics.TradeStopReached(1,99m,100m)&&
              NativeExecutableEconomics.TradeStopReached(-1,101m,100m)&&
              NativeExecutableEconomics.TradeStopReached(-1,100m,100m)&&
              !NativeExecutableEconomics.TradeStopReached(1,101m,100m)&&
              !NativeExecutableEconomics.TradeStopReached(-1,99m,100m),
            "The executable Trade stop comparison respects direction, gaps and equality");
        var first=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurFirst);
        var rank=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurRank);
        var cash=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurCash);
        var parity=new NativeUnifiedCloudParityAdapter(NativeUnifiedPortfolioEngine.EurFirst);
        var input=OfficialShape(1,3);
        var initial=first.Advance(input);
        check(initial==parity.Observe(input) && initial is {Pending:3,Held:0,
            FundingCapital:{PendingOpenMarginEur:3m,DemonstrableFreeMarginEur:297m}},
            "EUR FIRST reserves three simultaneous positions in a single 300 EUR book");
        check(rank.Advance(input).Pending==0 && rank.EurOpportunityReceipts.Any(x=>
            x.Decision=="WAIT_RECONCILED_PAYOFF_EVIDENCE"),
            "EUR RANK waits with no causally reconciled payoffs");
        check(cash.Advance(input) is {Held:0,Pending:0,ModelBook.CashEur:300m},
            "EUR CASH receives the same input and preserves its own 300 EUR");
        var next=OfficialShape(2,3);
        var later=first.Advance(next);
        check(later==parity.Observe(next) && later is {Held:3,Pending:0,
            FundingCapital:{HeldMarginEur:3m,PendingOpenMarginEur:0m}},
            "Three witnessed fills are repriced and equity-admitted after Pending");
        var restored=NativeUnifiedPortfolioEngine.Restore(first.Checkpoint());
        check(restored.ModelSummary==first.ModelSummary,"EUR checkpoint retains common funded book");
        var known=later.FundingCapital!;
        const string missingMark="MISSING_CURRENT_LIQUIDATION_MARK";
        check(NativeUnifiedPortfolioEngine.EurRejectedCapital(missingMark,later.ModelBook,
                  known with { OutstandingDebitCeilingEur=null })=="WAIT_UNBOUNDED_PORTFOLIO_FUNDING"&&
              NativeUnifiedPortfolioEngine.EurRejectedCapital(missingMark,
                  later.ModelBook with {LiquidationEquityEur=null},known)=="WAIT_"+missingMark,
            "EUR distinguishes missing collateral marks from fully marked equity with unbounded carry");
        ExplicitScenarioContinuity(check);
        ExplicitScenarioMultiDay(check);
        const long charge=1794002400000L;
        var bid=new NativeConditionalRolloverSide(charge-70_000,new long[]{100_000,100_001},true,charge+100_000);
        var ask=new NativeConditionalRolloverSide(charge-65_000,new long[]{100_010,100_012},true,charge+100_000);
        var fx=NativeConditionalRollover.UsdToEur(bid,ask,charge);
        check(fx is not null && fx.DebitToEur==1m && fx.CreditToEur==1m/1.00012m &&
            NativeConditionalRollover.MarketBid(bid,charge,-1m)==1.00001m,
            "Conditional rollover uses observed adverse endpoints without extending execution quote age");
        check(NativeConditionalRollover.UsdToEur(bid with {At=charge+1},ask,charge) is null &&
            NativeConditionalRollover.MarketBid(bid with {Complete=false},charge,-1m) is null,
            "Conditional rollover rejects post-charge and incomplete witnesses");
        AdaptiveEstimatorCausality(check);
        PredictiveCalibrationCausality(check);
        LateNetChangesRanking(check);
        ContractClocksAndDirectionalCosts(check);
        GeneralEurChoosesFundedCombination(check);
        var flexible=input.Markets[0] with {EurNativeClock=true};
        check(NativeUnifiedPortfolioEngine.EurFrameFollows(flexible,input.At+1_000,input.At+Step+2_000)&&
            !NativeUnifiedPortfolioEngine.EurFrameFollows(flexible,input.At+1_000,input.At+2*Step+2_000)&&
            !NativeUnifiedPortfolioEngine.EurFrameFollows(input.Markets[0],input.At+1_000,input.At+Step+2_000),
            "Native platform margin observation jitter permits adjacent slots but cannot bridge a missing slot");
        const long day=86_400_000L;
        var opens=new[]{Origin,Origin+day,Origin+4*day};
        NativeClosedMarketBar Read(int index)
        {
            if(index==2)throw new InvalidOperationException("The active daily OHLC must never be read");
            return new(opens[index],opens[index]+day,100m,102m,99m,101m,100);
        }
        var ready=NativeClosedMarketContext.WitnessedDailySessions(2,opens[2]+15_000,opens[2]+1,"TEST_D1",
            opens.Length,i=>opens[i],Read);
        var tooEarly=NativeClosedMarketContext.WitnessedDailySessions(2,opens[2],opens[2]-1,"TEST_D1",
            opens.Length,i=>opens[i],Read);
        check(ready is {Ready:true,DailyCalendarBreaks:1}&&ready.Bars[1].OpenAt==opens[1]&&!tooEarly.Ready,
            "Daily EUR context retains a calendar gap and requires a witnessed active successor");
    }

    static void AdaptiveEstimatorCausality(Action<bool,string> check)
    {
        const long day=86_400_000L;
        long start=Origin-Origin%day-day*9;
        NativeEurDecisionContext Context(int i)=>new(i%3==0?"A":"B","CLASS",180,
            Array.Empty<NativeEurBarState>(),0m,.10m,true)
            {MarketState=Enumerable.Range(0,16).Select(k=>k==12?null:(decimal?)((i%3-1)*.40m+k*.01m)).ToArray()};
        var rows=Enumerable.Range(0,96).Select(i=>
        {
            long decision=start+i/12*day+i%12*Step+15_000;
            decimal gross=i%3==0?1.1m:.4m;
            return new NativeEurCalibrationOutcome("row"+i,"FAMILY",1,decision+Step,decision+Step+1000,gross,gross-.2m,1m)
            {DecisionAt=decision,Context=Context(i)};
        }).ToArray();
        long cut=start+9*day;
        var set=new NativeEurCalibration(cut,Proof,rows);
        var model=NativeEurAdaptiveEstimator.Fit(set,true);
        var estimate=model.Payoff("FAMILY",1,Context(0),cut+Step,2m,.40m);
        var future=rows[^1] with {PositionId="later",AvailableAt=cut+Step,NetEur=1200m,GrossEur=1400m};
        var extra=NativeEurAdaptiveEstimator.Fit(set with {Outcomes=rows.Append(future).ToArray()},true);
        check(estimate is {ReconciledEpisodes:96,ObservationDays:8} &&
              estimate==extra.Payoff("FAMILY",1,Context(0),cut+Step,2m,.40m),
            "Adaptive EUR fits only matured labels, while preserving all clustered training observations");
        check(estimate is not null && estimate.NetMeanEur<=estimate.GrossMeanEur-.40m&&
            model.Payoff("FAMILY",1,Context(0),cut,2m,.40m) is null,
            "Adaptive EUR applies decimal executable costs and rejects same-clock model use");
        var local=NativeEurAdaptiveEstimator.Fit(set,false);
        var alternate=Context(0) with {MarketState=(decimal?[])Context(0).MarketState!.Clone()};
        alternate.MarketState![8]=-4m;
        check(local.Payoff("FAMILY",1,Context(0),cut+Step,2m,.40m)==
              local.Payoff("FAMILY",1,alternate,cut+Step,2m,.40m),
            "Local adaptive ablation uses no unregistered H1 feature or regime signal");
    }

    static void PredictiveCalibrationCausality(Action<bool,string> check)
    {
        const long day=86_400_000L;
        long start=Origin-Origin%day-day*18;
        NativeEurDecisionContext Context(bool high)=>new("S","CLASS",180,
            Array.Empty<NativeEurBarState>(),0m,.10m,true)
            {
                MarketState=Enumerable.Repeat<decimal?>(.1m,16).ToArray(),
                RelativeVolatility=Enumerable.Repeat<decimal?>(high ? .03m : .001m,7).ToArray()
            };
        var rows=Enumerable.Range(0,224).Select(i=>
        {
            long decision=start+i/16*day+i%16*Step+15_000;
            bool high=i%2==0;
            decimal gross=high?-.7m:1.2m;
            return new NativeEurCalibrationOutcome("v2-"+i,"FAMILY",1,decision+Step,decision+Step+1,gross,gross-.2m,1m)
                {DecisionAt=decision,Context=Context(high)};
        }).ToArray();
        long cut=start+15*day;
        var set=new NativeEurCalibration(cut,Proof,rows);
        var model=NativeEurAdaptiveEstimator.Fit(set,true,true,true);
        var low=model.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m);
        var high=model.Payoff("FAMILY",1,Context(true),cut+Step,2m,.4m);
        check(low?.PredictiveEvidence is {ValidationDays:>=2} && high?.PredictiveEvidence is not null &&
            low.NetMeanEur>high.NetMeanEur &&
            low.PredictiveEvidence.ConditionalNetPositiveFraction>high.PredictiveEvidence.ConditionalNetPositiveFraction,
            "Predictive EUR conditions monetary forecasts and positive probabilities on observed relative volatility");
        check(low?.PredictiveEvidence is { } evidence &&
            evidence.NetIndividualP10Eur<=evidence.NetIndividualP90Eur &&
            evidence.NetMeanStandardErrorEur>=0m&&evidence.EffectiveDays<=evidence.ValidationDays+1m&&
            low.NetMeanEur<=low.GrossMeanEur-.4m,
            "Predictive EUR separates individual residual dispersion from clustered mean uncertainty and executable cost floor");
        var future=rows[^1] with {PositionId="v2-future",AvailableAt=cut+Step,GrossEur=999m,NetEur=998m};
        var same=NativeEurAdaptiveEstimator.Fit(set with {Outcomes=rows.Append(future).ToArray()},true,true,true);
        check(low==same.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m)&&
            model.Payoff("FAMILY",1,Context(false),cut,2m,.4m) is null,
            "Predictive EUR never uses future outcomes or its own calibration clock");
        var adverse=model.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m,new(3,-.2,-.3,.02,.03));
        var favorable=model.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m,new(3,.2,.3,.02,.03));
        check(adverse is not null&&favorable is not null&&low is not null&&
            adverse.NetMeanEur<low.NetMeanEur&&favorable.NetMeanEur>low.NetMeanEur&&
            adverse.PredictiveEvidence!.ConditionalNetPositiveFraction<=low.PredictiveEvidence!.ConditionalNetPositiveFraction&&
            adverse.PredictiveEvidence.FeedbackDays==3,
            "Predictive EUR applies signed reconciled feedback and recomputes conditional evidence");
        var ranked=NativeEurAdaptiveEstimator.Fit(set,true,true,true,true);
        var rankedFuture=NativeEurAdaptiveEstimator.Fit(set with {Outcomes=rows.Append(future).ToArray()},true,true,true,true);
        using var receipt=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(ranked.Receipt()));
        var candidates=receipt.RootElement.GetProperty("Grid").EnumerateArray().Select(x=>x.GetProperty("Id").GetString()!).ToArray();
        check(candidates.Length==24&&candidates.Distinct().Count()==24&&
            candidates.Any(x=>x.Contains("_P3_S1.4"))&&candidates.Any(x=>x.Contains("_P8_S0.7")),
            "Ranked predictive grid searches independent transfer and slow-frame weights");
        var rankedPayoff=ranked.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m);
        check(rankedPayoff?.PredictiveEvidence?.Scope.StartsWith("RANKED_OUT_OF_TIME/",StringComparison.Ordinal)==true&&
            rankedPayoff==rankedFuture.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m),
            "Ranked opportunity calibration uses separate out-of-time dates and excludes future outcomes");
        var bands=NativeEurAdaptiveEstimator.Fit(set,true,true,true,true,true);
        var bandsFuture=NativeEurAdaptiveEstimator.Fit(set with {Outcomes=rows.Append(future).ToArray()},
            true,true,true,true,true);
        var bandPayoff=bands.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m);
        using var bandReceipt=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(bands.Receipt()));
        check(bandPayoff is not null&&bandPayoff==bandsFuture.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m)&&
            bandReceipt.RootElement.GetProperty("Objective").GetString()!.EndsWith("/FORECAST_BAND_RESIDUALS"),
            "Forecast magnitude residual calibration uses only matured outcomes and disjoint chronological support");
        NativeEurDecisionContext Activity(bool positive)=>Context(false) with
        {
            ClosedBarActivity=Enumerable.Range(0,14).Select(i=>(decimal?)(positive ? .8m : -.8m)).ToArray()
        };
        var activityRows=rows.Select((x,i)=>x with {Context=Activity(i%2!=0)}).ToArray();
        var activityModel=NativeEurAdaptiveEstimator.Fit(set with {Outcomes=activityRows},true,true,true,true,false,true);
        var favorableActivity=activityModel.Payoff("FAMILY",1,Activity(true),cut+Step,2m,.4m);
        var adverseActivity=activityModel.Payoff("FAMILY",1,Activity(false),cut+Step,2m,.4m);
        check(favorableActivity is not null&&adverseActivity is not null&&favorableActivity.NetMeanEur>adverseActivity.NetMeanEur,
            "Recovered closed-bar activity can change monetary forecasts independently of volatility");
        var thin=NativeEurAdaptiveEstimator.Fit(set with {Outcomes=rows.Take(32).ToArray()},true,true);
        check(thin.Payoff("FAMILY",1,Context(false),cut+Step,2m,.4m) is null,
            "Predictive EUR does not substitute in-sample residuals when out-of-time support is absent");
    }

    static void GeneralEurChoosesFundedCombination(Action<bool,string> check)
    {
        const long day=86_400_000L;
        Ucp1Frame Shape(long at)
        {
            var shape=OfficialShape(1,1,at-Step);
            var windows=NativeClosedMarketContext.CoverageWindows.Select(r=>
            {
                long width=NativeClosedMarketContext.Duration(r.Timeframe);
                long close=at-1;
                var bars=Enumerable.Range(0,r.Count).Select(i=>new NativeClosedMarketBar(
                    close-(r.Count-i)*width,close-(r.Count-i-1)*width,100m,100.40m,99.80m,100.20m,100)).ToArray();
                return new NativeBarWindow(r.Timeframe,r.Count,close,close,"SYNTHETIC",NativeBarStatus.Ready,bars);
            }).ToArray();
            return shape with {Markets=new[]{("A",180m),("B",95m),("C",95m)}.Select(x=>
            {
                var m=Named(shape.Markets[0],x.Item1);
                return m with {Quote=m.Quote with {Bid=100.20m,Ask=100.22m,MarginPerUnit=x.Item2},
                    M5=windows[1].Bars,M15=windows[2].Bars,EurTickSize=.01m,OfficialAssetClass="SYNTHETIC",
                    ClosedBars=new(at,windows),
                    EurMargins=new[]{new NativeEurMarginObservation(1,1m,x.Item2,at,Proof)},
                    FundingOffers=new[]{new NativeFundingOfferEvidence(m.Symbol,1,1m,at,at,at+Step,at+Step,0m,Proof)}};
            }).ToArray()};
        }
        var probe=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe);
        var fit=Shape(Origin);
        var observed=probe.Advance(fit);
        check(observed.Pending>0&&probe.EurOpportunityReceipts.Any(x=>
            x.Family==NativeGeneralOpportunity.Distribution&&x.Context?.MarketState?.Length==16),
            "General EUR evaluates broad direction, witnessed frames and net geometry in Core");
        var calibration=probe.ExportEurCalibration();
        var uncalibrated=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralSelect);
        var frame=Shape(Origin+Step);
        check(uncalibrated.Advance(frame).Pending==0&&uncalibrated.EurOpportunityReceipts.Any(x=>
            x.Decision=="WAIT_RECONCILED_PAYOFF_EVIDENCE"),"General EUR waits without supported monetary outcomes");

        var observations=fit.Markets.SelectMany(m=>Enumerable.Range(1,20).Select(i=>
        {
            long past=Origin-i*day;
            decimal net=m.Symbol=="A"?4m:3m;
            var context=probe.EurOpportunityReceipts.First(x=>x.Symbol==m.Symbol&&x.Context is not null).Context;
            return new NativeEurCalibrationOutcome(m.Symbol+i,NativeGeneralOpportunity.Distribution,1,past,past,
                net+.50m,net,1m){Context=context};
        })).ToArray();
        calibration=calibration with {Outcomes=observations};
        var contextual=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralSelect);
        contextual.LoadEurCalibration(calibration);
        var adapter=new NativeUnifiedCloudParityAdapter(NativeUnifiedPortfolioEngine.EurGeneralSelect);
        adapter.LoadEurCalibration(calibration);
        var pending=contextual.Advance(frame);
        var selected=contextual.EurOpportunityReceipts.Where(x=>x.Decision=="LONG_PENDING").ToArray();
        check(pending==adapter.Observe(frame) && selected.Select(x=>x.Symbol).SequenceEqual(new[]{"B","C"}) &&
            pending.FundingCapital?.PendingOpenMarginEur==190m && selected.All(x=>x.DisplacedAlternativeEur.HasValue),
            "General EUR chooses two jointly financed alternatives over the largest standalone forecast");
        var restored=NativeUnifiedPortfolioEngine.Restore(contextual.Checkpoint());
        var later=Shape(Origin+2*Step);
        var memoryProfile=new NativeEurDevelopmentProfile(){OriginalDecisionEpochId="SYNTHETIC_NATIVE_MEMORY_PARITY_20261203"};
        var memoryControl=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralSelect,eurDevelopmentProfile:memoryProfile);
        var recorded=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralSelect,
            eurDevelopmentProfile:memoryProfile with {CaptureOriginalDecisionMemory=true,CompactOriginalDecisionMemory=true});
        var memoryProbe=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe,eurDevelopmentProfile:memoryProfile);
        memoryProbe.Advance(fit);
        var memoryCalibration=memoryProbe.ExportEurCalibration() with {Outcomes=observations};
        memoryControl.LoadEurCalibration(memoryCalibration);recorded.LoadEurCalibration(memoryCalibration);
        check(memoryControl.Advance(frame)==recorded.Advance(frame)&&
            recorded.OriginalDecisions.Any(r=>NativeOriginalDecisionMemory.Read(r) is {Stage:"ADMISSION",EpisodeId:null}),
            "actual common-book memory conserves WAIT alternatives without changing the capital allocation");
        var memoryCopy=NativeUnifiedPortfolioEngine.Restore(recorded.Checkpoint());
        var memoryCloud=new NativeUnifiedCloudParityAdapter(NativeUnifiedPortfolioEngine.EurGeneralSelect);
        memoryCloud.Restore(recorded.Checkpoint());
        var recordedFill=recorded.Advance(later);
        check(recorded.OriginalDecisions.All(r=>NativeOriginalDecisionMemory.Read(r).LedgerEventChainSha256 is {Length:64}),
            "each actual stage forecast binds the known financial ledger prefix and registered evaluation epoch");
        check(memoryControl.Advance(later)==recordedFill&&memoryCopy.Advance(later)==recordedFill&&
            memoryCloud.Observe(later)==recordedFill&&memoryCloud.Checkpoint()==recorded.Checkpoint()&&
            memoryCopy.Checkpoint()==recorded.Checkpoint()&&recorded.OriginalDecisions.Any(r=>
                NativeOriginalDecisionMemory.Read(r) is {Stage:"FILL",Prediction:not null}),
            "Core restart preserves actual admission and revalidated fill forecasts with identical common-ledger events");
        var manage=Shape(Origin+3*Step);
        memoryControl.Advance(manage);recorded.Advance(manage);memoryCopy.Advance(manage);
        check(recorded.ModelSummary.EventChainHash==memoryControl.ModelSummary.EventChainHash&&
            memoryCopy.Checkpoint()==recorded.Checkpoint()&&recorded.OriginalDecisions.Any(r=>
                NativeOriginalDecisionMemory.Read(r).Stage=="MANAGEMENT"),
            "actual HOLD REDUCE CLOSE intent memory survives restart without inventing remaining-reward labels");
        // Start from the genuinely admitted synthetic common-book state:
        // B's stop output is unknown while its current liquidation is positive.
        var localUnknown=NativeUnifiedPortfolioEngine.Restore(restored.Checkpoint());
        var localCopy=NativeUnifiedPortfolioEngine.Restore(restored.Checkpoint());
        var localAdapter=new NativeUnifiedCloudParityAdapter(NativeUnifiedPortfolioEngine.EurGeneralSelect);
        localAdapter.Restore(restored.Checkpoint());
        var bPlan=localUnknown.CaptureCoreState(true).Plans.Values.Single(x=>x.Symbol=="B");
        var badMarket=later.Markets.Single(x=>x.Symbol=="B");
        decimal unsupportedSlip=(bPlan.Integrated!.Stop+badMarket.Quote.Bid)/2m;
        check(bPlan.Side==1&&unsupportedSlip>bPlan.Integrated.Stop&&unsupportedSlip<badMarket.Quote.Bid,
            "fill fixture independently establishes unsupported prospective stop and positive current liquidation");
        var unsupportedFill=later with {Markets=later.Markets.Select(m=>m.Symbol!="B"?m:
            m with {Quote=m.Quote with {LiquidationSlippagePerSide=unsupportedSlip}}).ToArray()};
        var localResult=localUnknown.Advance(unsupportedFill);
        check(localResult==localCopy.Advance(unsupportedFill)&&localResult==localAdapter.Observe(unsupportedFill)&&
            localUnknown.Checkpoint()==localCopy.Checkpoint()&&localUnknown.Checkpoint()==localAdapter.Checkpoint(),
            "actual Advance continues identically after local unsupported fill through Core restore and adapter");
        check(!localUnknown.OriginalModelEvents.Any(x=>x.Kind=="OPEN_FILL"&&x.Symbol=="B")&&
            localUnknown.OriginalModelEvents.Count(x=>x.Kind=="OPEN_FILL"&&x.Symbol=="C")==1&&
            localUnknown.OriginalModelEvents.Any(x=>x.Kind=="MODEL_OPEN_INTENT_EXPIRED"&&x.Symbol=="B")&&
            localUnknown.ModelSummary.OpenPositions==1&&localUnknown.CompleteModelTrips.Length==0&&
            localUnknown.ResearchDecisionCounts.ContainsKey("EUR_FILL_EXECUTABLE_PRICE_UNKNOWN"),
            "unsupported B refuses before fill and cash mutation while independent C fills on the same Advance");
        var cFill=localUnknown.OriginalModelEvents.Single(x=>x.Kind=="OPEN_FILL");
        check(localUnknown.ModelSummary.CashEur==300m-cFill.FeeEur&&
            localUnknown.ModelSummary.ClosedNetEur==0m,
            "refused local opportunity cannot debit fees or manufacture a closed economic result");

        check(contextual.Advance(later)==restored.Advance(later)&&adapter.Observe(later).Held==2,
            "General EUR revalidates fills and resumes the same reserved portfolio from a checkpoint");
        var checkedFuture=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralSelect);
        checkedFuture.LoadEurCalibration(calibration);
        var malformed=frame.Markets[0];
        var altered=malformed.ClosedBars!.Windows.Select(w=>w.Timeframe==NativeBarTimeframe.H1
            ?w with {Bars=w.Bars.Select(b=>b with {CloseAt=frame.At+Step}).ToArray()}:w).ToArray();
        check(checkedFuture.Advance(frame with {Markets=new[]{malformed with {ClosedBars=new(frame.At,altered)}}}).Pending==0,
            "General EUR rejects a claimed ready context containing future bars");

        var sparse=frame.Markets[1];
        var required=sparse.ClosedBars!.Windows.Where(w=>w.Timeframe is NativeBarTimeframe.M5 or NativeBarTimeframe.M15)
            .ToArray();
        var sparseFrame=frame with {Markets=new[]{sparse with {ClosedBars=new(frame.At,required)}}};
        var strictProbe=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe);
        var available=new NativeEurDevelopmentProfile(UseAvailableContext:true,MinimumEpisodes:12);
        var recoveredProbe=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe,eurDevelopmentProfile:available);
        check(strictProbe.Advance(sparseFrame).Pending==0&&recoveredProbe.Advance(sparseFrame).Pending==1&&
            recoveredProbe.EurOpportunityReceipts.All(x=>x.Family==NativeGeneralOpportunity.Distribution),
            "Registered EUR profile uses absent optional windows without creating an H1 equilibrium or changing the old policy");
        var recoveredModel=recoveredProbe.ExportEurCalibration() with {Outcomes=observations};
        var revisable=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralSelect,eurDevelopmentProfile:available);
        revisable.LoadEurCalibration(recoveredModel);
        revisable.Advance(later);
        var beforeRecalibration=revisable.ModelSummary;
        var observerPrevious=recoveredModel with{OpportunityEpisodeLabels=true};
        var observerNext=observerPrevious with{ObservationThrough=later.At};
        NativeUnifiedPortfolioEngine.VerifyCumulativeOpportunityRefresh(observerPrevious,observerNext);
        bool observerRejected=false;
        try{NativeUnifiedPortfolioEngine.VerifyCumulativeOpportunityRefresh(observerPrevious,
            observerNext with{Outcomes=observerNext.Outcomes.Skip(1).ToArray()});}
        catch(ArgumentException){observerRejected=true;}
        check(observerRejected,"independent observer refresh cannot silently lose previously matured opportunity labels");
        observerRejected=false;
        var backdated=observerPrevious.Outcomes[0] with{PositionId="backdated-new-observer-label"};
        try{NativeUnifiedPortfolioEngine.VerifyCumulativeOpportunityRefresh(observerPrevious,
            observerNext with{Outcomes=observerNext.Outcomes.Append(backdated).ToArray()});}
        catch(ArgumentException){observerRejected=true;}
        check(observerRejected,"new observer label cannot retroactively advance old learning history");
        var timely=backdated with{PositionId="newly-matured-observer-label",AvailableAt=later.At};
        NativeUnifiedPortfolioEngine.VerifyCumulativeOpportunityRefresh(observerPrevious,
            observerNext with{Outcomes=observerNext.Outcomes.Append(timely).ToArray()});
        observerRejected=false;
        try{NativeUnifiedPortfolioEngine.VerifyCumulativeOpportunityRefresh(observerPrevious,
            observerNext with{Outcomes=observerNext.Outcomes.Select((x,i)=>i==0?x with{NetEur=x.NetEur+1m}:x).ToArray()});}
        catch(ArgumentException){observerRejected=true;}
        check(observerRejected,"observer refresh cannot replace a settled historical monetary outcome");
        var matured=recoveredModel with {ObservationThrough=later.At};
        revisable.UpdateEurResearchCalibration(matured);
        check(revisable.ModelSummary==beforeRecalibration&&
            NativeUnifiedPortfolioEngine.Restore(revisable.Checkpoint()).ModelSummary==beforeRecalibration,
            "Recalibration preserves the common cash, margin, risk and intent chain across the walk-forward boundary");
        try
        {
            revisable.UpdateEurResearchCalibration(matured with {ObservationThrough=later.At+Step});
            check(false,"future calibration must be rejected");
        }
        catch(ArgumentException)
        {
            check(revisable.ModelSummary==beforeRecalibration,"future calibration is rejected without changing the EUR book");
        }

        check(NativeCompleteDistribution.ContextDistance(new[]{0m,1m},new[]{0m,0m})>
            NativeCompleteDistribution.ContextDistance(new[]{0m,1m},new[]{0m,1m}),
            "Extended local distance distinguishes observed zero from missing context");
        var contextSamples=Enumerable.Range(1,8).SelectMany(i=>Enumerable.Range(0,8).SelectMany(j=>new[]{
            new NativeCompleteSample("A",Origin-i*day+j*Step,Origin-i*day+(j+1)*Step,new[]{0m,1m},1m){AssetClass="CLASS_A"},
            new NativeCompleteSample("B",Origin-i*day+j*Step,Origin-i*day+(j+1)*Step,new[]{0m,1m},-1m){AssetClass="CLASS_B"}
        })).Append(new NativeCompleteSample("A",Origin-Step,Origin,new[]{0m,1m},1000m){AssetClass="CLASS_A"}).ToArray();
        var contextDistribution=new NativeCompleteDistribution(contextSamples,false){MaskedEconomicContext=true};
        var positive=contextDistribution.Predict(new[]{0m,1m},Origin,1m,out _,"A","CLASS_A");
        var negative=contextDistribution.Predict(new[]{0m,1m},Origin,1m,out _,"B","CLASS_B");
        check(positive?.Mean==1m&&negative?.Mean==-1m,
            "Extended local prediction ranks prior contextual samples and excludes settlement at decision clock");
        var extendedProfile=available with {UseRecoveredLocalPayoff=true,UseExtendedLocalPayoff=true};
        var extendedBook=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralSelect,eurDevelopmentProfile:extendedProfile);
        extendedBook.LoadEurCalibration(recoveredModel with {Outcomes=observations.Select(o=>o with {DecisionAt=o.ClosedAt-Step}).ToArray()});
        var extendedSparse=later.Markets[1];
        var extendedSparseWindows=extendedSparse.ClosedBars!.Windows.Where(w=>w.Timeframe is NativeBarTimeframe.M5 or NativeBarTimeframe.M15).ToArray();
        var extendedSparseFrame=later with {Markets=new[]{extendedSparse with {ClosedBars=new(later.At,extendedSparseWindows)}}};
        check(extendedSparseFrame.At>recoveredModel.ObservationThrough,
            "Extended local decision follows the calibration observation boundary");
        extendedBook.Advance(extendedSparseFrame);
        check(extendedBook.EurOpportunityReceipts.Any(o=>o.Payoff?.Cohort=="EXTENDED_MASKED_CONTEXT_LOCAL_DISTRIBUTION"),
            "Extended local payoff can use a causal sparse frame in the common EUR book");

        var tickProfile=available with {ModeledStopLatencyMs=100L};
        var tickBook=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe,eurDevelopmentProfile:tickProfile);
        tickBook.Advance(sparseFrame);
        var laterSingle=later with {Markets=new[]{later.Markets[1]}};
        var entered=tickBook.Advance(laterSingle);
        var watch=tickBook.ProtectionWatches().Single();
        long touched=later.At+1_791L;
        Ucp1Frame Tick(long at,decimal bid,Ucp1StopTouch[] touches,Ucp1StopQuote[] quotes)
        {
            var market=laterSingle.Markets[0];
            return new Ucp1Frame(at,new[]{market with {Quote=market.Quote with
                {At=at,Bid=bid,Ask=bid+.02m,LiquidationSlippagePerSide=.02m}}})
            {
                FundingEvidence=new[]{new NativeAccruedFundingEvidence(watch.PositionId,watch.Symbol,watch.Side,
                    1m,later.At,at,at,0m,null,Proof)},
                Protection=new(true,touches,quotes,Array.Empty<string>())
            };
        }
        var trigger=tickBook.Advance(Tick(touched,watch.Stop-.03m,
            new[]{new Ucp1StopTouch(watch.PositionId,watch.Stop-.03m,watch.Stop-.01m,true)},Array.Empty<Ucp1StopQuote>()));
        check(trigger is {Held:1,Pending:1,CloseFills:0}&&trigger.Proposed==entered.Proposed&&
            tickBook.OriginalModelEvents.Last().Kind=="MODEL_NATIVE_STOP_TRIGGER",
            "A Trade tick latches protection between decisions and leaves cash and the held position unsettled");
        var resumed=NativeUnifiedPortfolioEngine.Restore(tickBook.Checkpoint());
        var observedQuote=new[]{new Ucp1StopQuote(watch.PositionId,true)};
        var premature=Tick(touched+99L,watch.Stop-.06m,Array.Empty<Ucp1StopTouch>(),observedQuote);
        check(tickBook.Advance(premature)==resumed.Advance(premature)&&tickBook.ModelSummary.OpenPositions==1,
            "Protection survives checkpoint and cannot fill before the registered modeled latency");
        var exitFrame=Tick(touched+101L,watch.Stop-.10m,Array.Empty<Ucp1StopTouch>(),observedQuote);
        check(tickBook.Advance(exitFrame)==resumed.Advance(exitFrame)&&tickBook.ModelSummary is {OpenPositions:0,CompleteRoundTrips:1}&&
            tickBook.OriginalModelEvents.Last().ExecutionPrice==watch.Stop-.12m&&
            tickBook.CompleteModelTrips.Single().StopExecution is
                {Trigger.MinimumGap:.01m,Trigger.MaximumGap:.03m,MinimumMoveAfterTrigger:.07m,MaximumMoveAfterTrigger:.09m,
                 ModeledSlippage:.02m,TickFillQuote:true,CompleteSinceTrigger:true}&&
            tickBook.ExportEurCalibration().Outcomes.Single().AvailableAt==exitFrame.At,
            "Stop execution binds a later quote, distinguishes trigger gap, waiting move and slippage, and then matures a label");

        var intentBook=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe,
            eurDevelopmentProfile:tickProfile with {ObserveIntentExecutionOnTicks=true});
        var intended=intentBook.Advance(sparseFrame);
        var order=intentBook.IntentWatches().Single();
        Ucp1Frame ExecutionQuote(long at)
        {
            var market=sparseFrame.Markets.Single();
            return new Ucp1Frame(at,new[]{market with {Quote=market.Quote with {At=at},
                FundingOffers=market.FundingOffers!.Select(o=>o with {NextScheduledManagementAt=at+Step,
                    CoveredThrough=at+Step}).ToArray()}})
            {
                Protection=new(true,Array.Empty<Ucp1StopTouch>(),Array.Empty<Ucp1StopQuote>(),Array.Empty<string>())
                    {ExecutableIntentIds=new[]{order.PositionId}}
            };
        }
        check(order.Opening&&order.Buy&&intentBook.Advance(ExecutionQuote(order.FillNotBefore-1)).Pending==1,
            "An opening intent retains its closed-bar decision and rejects a premature ASK fill");
        var intrabar=intentBook.Advance(ExecutionQuote(order.FillNotBefore+1));
        check(intrabar is {Pending:0,Held:1,OpenFills:1}&&intrabar.Proposed==intended.Proposed&&
              intentBook.OriginalModelEvents.Last(e=>e.Kind=="OPEN_FILL").At==order.FillNotBefore+1,
            "An executable quote fills the existing intent between bars without generating another decision");
    }

    static void ExplicitScenarioContinuity(Action<bool,string> check)
    {
        string scenario=new string('b',64);
        var book=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurFirst,fundingScenarioId:scenario);
        Ucp1Frame Conditional(Ucp1Frame x)=>x with {Markets=x.Markets.Select(m=>m with
            {FundingOffers=m.FundingOffers?.Select(o=>o with {ScenarioId=scenario}).ToArray()}).ToArray()};
        var first=book.Advance(Conditional(OfficialShape(1,1)));
        check(first.Pending==1&&first.FundingCapital is {DemonstrableEquityEur:null,ConditionalEquityEur:300m},
            "Scenario uses common capital without representing it as demonstrated equity");
        var pendingCopy=NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(book.HistoricalEurCheckpoint());
        var fillFrame=Conditional(OfficialShape(2,1));
        check(book.Advance(fillFrame)==pendingCopy.Advance(fillFrame)&&
            book.HistoricalEurCheckpoint()==pendingCopy.HistoricalEurCheckpoint(),
            "Research checkpoint preserves pending admission, fill and diagnostic state exactly");
        var fill=book.OriginalModelEvents.Last(e=>e.Kind=="OPEN_FILL");
        var frame=OfficialShape(3,1,bid:102.20m,offer:false);
        var proof=new NativeAccruedFundingEvidence(fill.PositionId,fill.Symbol,fill.Side,fill.Units,
            fill.At,frame.At,frame.At,-.05m,null,Proof);
        var before=book.Checkpoint();
        try {book.Advance(frame with {FundingEvidence=new[]{proof}});check(false,"Scenario must reject unlabeled amount");}
        catch(ArgumentException){check(before==book.Checkpoint(),"Unlabeled funding rejection is atomic");}
        var observed=book.Advance(frame with {FundingEvidence=new[]{proof with {ScenarioId=scenario,ExactSignedEur=null,ConditionalSignedEur=-.05m,SourceAcquiredAt=frame.At+Step}}});
        check(observed.FundingCapital is {DemonstrableEquityEur:null,ConditionalEquityEur:>0m,PostedFinancingEur:-.05m},
            "Conditional debit affects the same cash ledger and admission equity");
        var heldState=book.HistoricalEurCheckpoint();
        using(var stream=new System.IO.MemoryStream())
        {
            book.WriteHistoricalEurCheckpoint(stream,structured:true);
            var streamed=System.Text.Encoding.UTF8.GetString(stream.ToArray());
            using var document=System.Text.Json.JsonDocument.Parse(streamed);
            check(document.RootElement.GetProperty("Version").GetString()=="EUR_RESEARCH_STATE_V2"&&
                document.RootElement.GetProperty("CoreState").ValueKind==System.Text.Json.JsonValueKind.Object&&
                document.RootElement.GetProperty("CoreCheckpoint").ValueKind==System.Text.Json.JsonValueKind.Null,
                "V2 historical checkpoint writes Core as an object without an escaped full Core string");
            check(NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(streamed).HistoricalEurCheckpoint()==heldState,
                "Streamed historical checkpoint preserves restored monetary state");
        }
        var restored=NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(heldState);
        check(restored.HistoricalEurCheckpoint()==heldState,"Research checkpoint roundtrips held financing state and traces");
        check(restored.FundingScenarioId==scenario&&restored.ModelSummary==book.ModelSummary,
            "Scenario identity and monetary state survive checkpoint");
        var next=OfficialShape(4,1,bid:102.20m,offer:false);
        var missing=restored.Advance(next);
        check(missing.FundingCapital is {ConditionalEquityEur:null,DemonstrableEquityEur:null},
            "Missing scenario evidence remains unbounded, not zero");
        try {new NativeUnifiedCloudParityAdapter(NativeUnifiedPortfolioEngine.EurFirst).Restore(book.Checkpoint());
            check(false,"Cloud cannot restore scenario");}
        catch(ArgumentException){check(true,"Cloud rejects scenario checkpoint");}
        var calibration=book.ExportEurCalibration();
        try {new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurRank).LoadEurCalibration(calibration);
            check(false,"Ordinary rank cannot load scenario calibration");}
        catch(ArgumentException){check(true,"Scenario calibration cannot cross into ordinary rank");}
        new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurRank,fundingScenarioId:scenario).LoadEurCalibration(calibration);
        check(book.Advance(next)==missing&&book.HistoricalEurCheckpoint()==restored.HistoricalEurCheckpoint(),
            "Continued and restored held books preserve unknown funding, ledger and diagnostic state");
    }

    static void ExplicitScenarioMultiDay(Action<bool,string> check)
    {
        const long day=86_400_000L;
        string scenario=new string('c',64);
        var first=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurFirst,fundingScenarioId:scenario);
        Ucp1Frame FrameWithScenario(int slot,long at,decimal bid=100.95m,bool offer=true)
        {
            var frame=OfficialShape(slot,1,at,bid,offer);
            return frame with {Markets=frame.Markets.Select(m=>m with
                {FundingOffers=m.FundingOffers?.Select(o=>o with {ScenarioId=scenario}).ToArray()}).ToArray()};
        }
        for(int i=0;i<20;i++)
        {
            long start=Origin+i*day;
            var admitted=first.Advance(FrameWithScenario(1,start));
            if(admitted.Pending!=1)throw new InvalidOperationException("Scenario did not resume on next day");
            first.Advance(FrameWithScenario(2,start));
            var fill=first.OriginalModelEvents.Last(e=>e.Kind=="OPEN_FILL");
            first.Advance(FrameWithScenario(3,start,102.20m,false));
            first.Advance(FrameWithScenario(4,start,102.20m,false));
            first.Advance(FrameWithScenario(5,start,102.20m,false));
            var frame=FrameWithScenario(6,start,102.20m,false);
            var proof=new NativeAccruedFundingEvidence(fill.PositionId,fill.Symbol,fill.Side,fill.Units,
                fill.At,start+5*Step,frame.At,null,null,Proof)
                {ScenarioId=scenario,ConditionalSignedEur=-.01m,SourceAcquiredAt=frame.At+day};
            var result=first.Advance(frame with {FundingEvidence=new[]{proof}});
            if(result.FundingCapital is not {ConditionalEquityEur:>0m,DemonstrableEquityEur:null,OutstandingClosedWindows:0})
                throw new InvalidOperationException("Scenario cash continuity failed");
        }
        var calibration=first.ExportEurCalibration();
        var rank=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurRank,fundingScenarioId:scenario);
        rank.LoadEurCalibration(calibration);
        var comparison=rank.Advance(FrameWithScenario(1,Origin+20*day));
        check(calibration.Outcomes.Length==20&&calibration.Outcomes.Select(x=>x.ClosedAt/day).Distinct().Count()==20&&
            comparison.Pending==1&&comparison.FundingCapital is {DemonstrableEquityEur:null,ConditionalEquityEur:300m},
            "Conditional financing restores multi-day capital and causally transfers sufficient EUR outcomes into RANK");
    }

    static void ContractClocksAndDirectionalCosts(Action<bool,string> check)
    {
        var c=OfficialShape(1,1).Markets[0].Contract with
            {CommissionType=3,PreciseRateWire=10_000,SwapPeriodHours=6,SwapTimeUtcMinute=240};
        var quote=NativeBrokerContractCosts.QuoteBothDirections(c,
            new(Origin,100m,101m,1m,1m,1m,null,1m,1m,0m)).Quote;
        check(quote is {ExitFeePerUnit:.101m,SellFeePerUnit:.100m} &&
            NativeExecutableEconomics.EstimateNet(quote,quote,1,1m,101m,100m,0m)==-1.201m &&
            NativeExecutableEconomics.EstimateNet(quote,quote,-1,1m,100m,101m,0m)==-1.201m,
            "Official proportional commission uses the witnessed bid on sells and ask on buys");
        long midnight=Origin/86_400_000L*86_400_000L;
        check(NativeBrokerContractCosts.NextScheduledSwapCharge(c,midnight+23*3_600_000L)==
            midnight+28*3_600_000L&&NativeBrokerContractCosts.NextScheduledSwapCharge(
                c with {SwapTimeUtcMinute=null},Origin) is null,
            "Rollover respects the first charge hour and preserves an absent official clock");
        long friday=1786140000000L,day=86_400_000L;
        var daily=c with {ObservedAtUtcMs=friday-day*2,SwapPeriodHours=24,SwapTimeUtcMinute=1320,
            ChargeSwapAtWeekends=false,SkipSwapPeriods=1,TripleSwapWeekday=5,
            SwapCalculationType=0,PipPosition=0,LongSwap=-2m,ShortSwap=0m};
        long from=friday-day-1,through=friday+3*day;
        var eligible=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(daily,from,through,1,1m,false);
        var consulted=new List<long>();
        decimal? settled=NativeBrokerContractCosts.ObservedDailySwapEur(daily,from,through,1,1m,false,0,2,2,
            at=>{consulted.Add(at);return new(null,new NativeOriginalFxRate(1m,1.25m,new[]{"FX"}));},null,SwapAccrualRounding.PerChargeMoneyDigits);
        check(eligible is not null&&eligible.SequenceEqual(new[]{friday,through})&&consulted.SequenceEqual(eligible)&&settled==-10m,
            "Recovery and settlement use the same skipped Thursday, excluded weekend, Friday triple and debit FX");
        check(NativeBrokerContractCosts.ObservedDailySwapChargeClocks(daily,from,through,-1,1m,false) is {Length:0}&&
            NativeBrokerContractCosts.ObservedDailySwapChargeClocks(daily with {ChargeSwapAtWeekends=null},from,through,1,1m,false) is null,
            "Zero-rate and unknown-calendar funding remain distinct");

    }

    static void LateNetChangesRanking(Action<bool,string> check)
    {
        var profitable=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurFirst);
        var financed=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurFirst);
        const long day=86_400_000L;
        Ucp1Frame Evidence(Ucp1Frame frame,LedgerEvent fill,long through,decimal amount)
            =>frame with {FundingEvidence=new[]{new NativeAccruedFundingEvidence(fill.PositionId,fill.Symbol,
                fill.Side,fill.Units,fill.At,through,frame.At,amount,null,Proof)}};
        void Cycle(NativeUnifiedPortfolioEngine book,long origin,decimal late)
        {
            book.Advance(OfficialShape(1,1,origin));
            book.Advance(OfficialShape(2,1,origin));
            var fill=book.OriginalModelEvents.Last(e=>e.Kind=="OPEN_FILL");
            book.Advance(OfficialShape(3,1,origin,102.20m,offer:false));
            book.Advance(OfficialShape(4,1,origin,102.20m,offer:false));
            var closed=book.Advance(OfficialShape(5,1,origin,102.20m,offer:false));
            if(closed is not {Held:0,ModelBook.CompleteRoundTrips:>0})
                throw new InvalidOperationException("EUR test failed to close an observed favorable episode");
            book.Advance(Evidence(OfficialShape(6,1,origin,102.20m,offer:false),fill,origin+5*Step,late));
        }
        for(int i=0;i<20;i++)
        {
            Cycle(profitable,Origin+i*day,0m);
            Cycle(financed,Origin+i*day,-2m);
        }

        var positiveRank=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurRank);
        var negativeRank=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurRank);
        positiveRank.CalibrateEurRankFrom(profitable);
        negativeRank.CalibrateEurRankFrom(financed);
        var input=OfficialShape(1,1,Origin+20*day);
        var invalidClock=OfficialShape(1,1,Origin+19*day);
        var before=negativeRank.Checkpoint();
        try
        {
            negativeRank.Advance(invalidClock);
            check(false,"RANK cannot read a calibration completed after its decision");
        }
        catch(ArgumentException)
        {
            check(negativeRank.Checkpoint()==before,"Future calibration rejection is atomic");
        }
        negativeRank=NativeUnifiedPortfolioEngine.Restore(before);
        check(positiveRank.ModelSummary.CashEur==300m&&negativeRank.ModelSummary.CashEur==300m,
            "RANK calibration carries no cash from the FIRST ledger");
        check(positiveRank.Advance(input).Pending==1&&negativeRank.Advance(input).Pending==0,
            "Same recurrent gross with a late financing debit changes the actual RANK decision");
        var positive=positiveRank.EurOpportunityReceipts.Single().Payoff;
        var negative=negativeRank.EurOpportunityReceipts.Single().Payoff;
        check(positive is {GrossLowerEur:>0m,NetLowerEur:>0m} &&
            negative is {GrossLowerEur:>0m,NetLowerEur:<0m} &&
            positive.GrossLowerEur==negative.GrossLowerEur,
            "RANK keeps gross and reconciled net separate through settlement, scoring and admission");
    }
}
