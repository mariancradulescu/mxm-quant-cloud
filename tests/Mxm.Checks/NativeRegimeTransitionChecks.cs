using Mxm.Core;

internal static class NativeRegimeTransitionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var bars=Enumerable.Range(0,6).Select(i=>new NativeClosedMarketBar(i*1000,(i+1)*1000,
            100m,101m,99m,100m,10)).ToArray();
        bars[^1]=bars[^1] with {High=103m,Close=102m};
        check(NativeRegimeTransition.Shape(bars,6001,1)?.Shape==1&&
            NativeRegimeTransition.Shape(bars,6001,-1)?.Shape==-1,"regime breakout uses offer direction and excludes its own range");
        check(NativeRegimeTransition.Shape(bars,6000,1) is null&&
            NativeRegimeTransition.Shape(bars.Select((b,i)=>i==2?b with {OpenAt=b.OpenAt+1}:b).ToArray(),6001,1) is null,
            "regime state rejects forming or discontinuous context");
        var state=new NativeRegimeTransitionState(1,3,1,null);
        var context=new NativeEurDecisionContext("A","FX",0,new[]{new NativeEurBarState(NativeBarTimeframe.H1,1,true)},0m,.1m,true)
            {RegimeTransition=state};
        NativeEurCalibrationOutcome Outcome(int day,decimal gross,NativeRegimeTransitionState shape,long? available=null)
            =>new("EP"+day+"/"+gross,"FAMILY",1,day*86_400_000L,available??day*86_400_000L,gross,gross-.1m,1m)
                {Context=context with {RegimeTransition=shape}};
        var losses=Enumerable.Range(1,3).Select(day=>Outcome(day,-1m,state)).ToArray();
        var other=Enumerable.Range(1,8).Select(day=>Outcome(day,10m,state with {Slow=2}));
        var estimate=NativeRegimeTransition.Estimate(losses.Concat(other),"FAMILY",1,context,10*86_400_000L,3,3,0m);
        check(estimate is {GrossMeanEur:<0m}&&estimate.Cohort!.EndsWith("REGIME_TRANSITION_LEVEL:0"),
            "supported adverse transition never falls back to profitable broader history");
        var future=losses.Select(x=>x with {AvailableAt=10*86_400_000L});
        check(NativeRegimeTransition.Estimate(future,"FAMILY",1,context,10*86_400_000L,3,3,0m) is null,
            "regime labels require settlement strictly before the decision");
        // Forward distribution is a different target from current-state payoff.
        const long dayMs=86_400_000L,horizon=900_000L;
        var origin=new NativeRegimeTransitionState(1,1,1,null);
        var inverse=new NativeRegimeTransitionState(-1,-1,-1,null);
        var query=new NativeForwardRegimeForecast.Query("A","FAMILY",1,5*dayMs,horizon,origin);
        NativeForwardRegimeForecast.Label Label(string id,long start,NativeRegimeTransitionState from,
            NativeRegimeTransitionState to,long? availability=null)
            =>new(id,"A","FAMILY",1,start,start+horizon,availability??start+horizon,from,to);
        var labels=new[]{Label("a",dayMs,origin,origin),Label("b",2*dayMs,inverse,inverse),
            Label("c",2*dayMs+horizon,inverse,inverse),Label("future",4*dayMs,origin,inverse,5*dayMs)};
        var neutral=new NativeForwardRegimeForecast.Weights(0m,0m,0m,0m);
        var matches=new NativeForwardRegimeForecast.Weights(1m,1m,1m,100m);
        var baseline=NativeForwardRegimeForecast.Predict(labels,query,neutral)!;
        var forecast=NativeForwardRegimeForecast.Predict(labels,query,matches)!;
        check(baseline.Observations==3&&baseline.Days==2&&baseline.Up==.5m&&baseline.Down==.5m,
            "forward regime excludes unmatured targets and balances unequal origin-day counts");
        check(forecast.Up==.8m&&forecast.Expanding==.8m&&forecast.Cells.Sum(x=>x.Probability)==1m&&
            forecast.EffectiveDays<2m&&forecast.LatestAvailableAt<query.At,
            "forward regime marginal matching gives no bonus for missing peer state");
        check(NativeForwardRegimeForecast.Brier(forecast,origin)<NativeForwardRegimeForecast.Brier(baseline,origin)&&
            NativeForwardRegimeForecast.Brier(forecast,inverse)>NativeForwardRegimeForecast.Brier(baseline,inverse),
            "proper score distinguishes predictive success from confident failure");
        check(NativeForwardRegimeForecast.Predict(labels,query with {HorizonMs=horizon*2},matches) is null&&
            NativeForwardRegimeForecast.Predict(labels,query with {Symbol="B"},matches) is null,
            "forward regime does not silently transfer across horizons or instruments");
        var reordered=NativeForwardRegimeForecast.Predict(labels.Reverse(),query,matches)!;
        check(reordered.Cells.SequenceEqual(forecast.Cells),"forward probabilities invariant to label order");
        bool duplicateRejected=false,immatureRejected=false;
        try{NativeForwardRegimeForecast.Predict(labels.Append(labels[0] with {Id="new-id"}),query,matches);}
        catch(ArgumentException){duplicateRejected=true;}
        try{NativeForwardRegimeForecast.Predict(new[]{labels[0] with {AvailableAt=dayMs}},query,matches);}
        catch(ArgumentException){immatureRejected=true;}
        check(duplicateRejected&&immatureRejected,"forward labels reject duplicated origins and pre-target availability");
        var priorPath=NativeForwardPathTarget.Describe(new[]{new NativeClosedMarketBar(0,1000,100m,103m,99m,102m,10)},1000)!;
        var futureBar=new NativeClosedMarketBar(2000,3000,100m,110m,97m,105m,10);
        var futurePath=NativeForwardPathTarget.Subsequent(new[]{futureBar},priorPath,1001,1000);
        check(futurePath is not null&&futurePath.Value.Path.CloseMoveBps==500m&&
            futurePath.Value.Path.UpBps==1000m&&futurePath.Value.Path.DownBps==300m&&futurePath.Value.Expansion==1,
            "strict path target measures realized return and excursions from future entry proxy");
        check(NativeForwardPathTarget.Subsequent(new[]{futureBar with {OpenAt=1000,CloseAt=2000}},priorPath,1001,1000) is null&&
            NativeForwardPathTarget.Subsequent(new[]{futureBar},priorPath,1000,1000) is null,
            "strict path rejects partial overlap with the decision or unclosed reference");
        check(NativeForwardPathTarget.Describe(new[]{futureBar,futureBar with {OpenAt=4000,CloseAt=5000}},1000) is null,
            "strict path refuses gaps instead of imputing a continuous trajectory");
        var observedPath=futurePath??throw new InvalidOperationException("STRICT_PATH_SYNTHETIC_TARGET");
        var category=NativeForwardPathTarget.Category(observedPath.Path,observedPath.Expansion);
        var point=NativeForwardPathTarget.Point(category,1001);
        check(NativeForwardRegimeForecast.Brier(point,category)==0m&&
            NativeForwardRegimeForecast.Brier(point,category with {Fast=-1})==2m,
            "persistence point mass provides a proper matched probability comparator");
        var rewardRows=new[]{
            new NativeMatureRewardFeedback.Outcome("r1","A","F",1,dayMs,dayMs+1,dayMs+2,1m,.5m),
            new NativeMatureRewardFeedback.Outcome("r2","A","F",1,2*dayMs,2*dayMs+1,2*dayMs+2,-1m,-1.5m),
            new NativeMatureRewardFeedback.Outcome("future","A","F",1,3*dayMs,3*dayMs+1,4*dayMs,99m,99m)};
        NativeMatureRewardFeedback.Validate(rewardRows);
        var rewardErrors=new[]{
            new NativeMatureRewardFeedback.Error("e1","A","F",1,"ADMISSION",dayMs,dayMs+1,dayMs+2,-1m,-1m,-.5m),
            new NativeMatureRewardFeedback.Error("e2","A","F",1,"FILL",dayMs,dayMs+1,dayMs+2,1m,1m,.5m),
            new NativeMatureRewardFeedback.Error("e3","A","F",1,"ADMISSION",3*dayMs,3*dayMs+1,4*dayMs,99m,99m,1m)};
        var admission=NativeMatureRewardFeedback.Predict(rewardRows,rewardErrors,"A","F",1,"ADMISSION",4*dayMs,30,1,1m)!;
        var fill=NativeMatureRewardFeedback.Predict(rewardRows,rewardErrors,"A","F",1,"FILL",4*dayMs,30,1,1m)!;
        check(admission.Baseline.Observations==2&&admission.Baseline.NetR==-.5m&&admission.FeedbackObservations==1&&admission.FeedbackWeight==.5m,
            "reward calibration excludes same-clock settlement and balances mature outcomes");
        check(admission.Adaptive.NetR==-1m&&fill.Adaptive.NetR==0m&&admission.Adaptive.Positive==.25m&&fill.Adaptive.Positive==.75m,
            "reward correction separates admission and fill and retains adverse residuals");
        bool rewardDuplicate=false;
        try{NativeMatureRewardFeedback.Validate(rewardRows.Append(rewardRows[0] with {Id="duplicate"}));}
        catch(ArgumentException){rewardDuplicate=true;}
        check(rewardDuplicate&&NativeMatureRewardFeedback.Predict(rewardRows,rewardErrors,"A","F",-1,"ADMISSION",4*dayMs,30,1,1m) is null,
            "reward feedback rejects duplicate origins and unrelated directions");
        var items=new[]{(Symbol:"A",Net:3m),(Symbol:"B",Net:2m),(Symbol:"C",Net:1.9m)};
        decimal Utility(IReadOnlyList<(string Symbol,decimal Net)> x)=>
            x.Sum(a=>a.Net/(1m+x.Count(b=>b.Symbol!=a.Symbol&&new[]{a.Symbol,b.Symbol}.All(s=>s is "A" or "B"))));
        var selected=NativeEurMonetaryAllocation.Search(items,x=>x.Symbol,x=>x.Net,(_,previous)=>previous.Count<2,8,Utility);
        var reversed=NativeEurMonetaryAllocation.Search(items.Reverse().ToArray(),x=>x.Symbol,x=>x.Net,(_,previous)=>previous.Count<2,8,Utility);
        check(selected.Items.Select(x=>x.Symbol).ToHashSet().SetEquals(new[]{"A","C"})&&
            selected.ValueEur==reversed.ValueEur,"marginal utility favors distinct opportunity under actual capacity and is order invariant");
        var original=NativeEurMonetaryAllocation.Search(items,x=>x.Symbol,x=>x.Net,(_,previous)=>previous.Count<2,8);
        check(original.Items.Select(x=>x.Symbol).ToHashSet().SetEquals(new[]{"A","B"})&&original.ValueEur==5m,
            "legacy additive monetary search remains unchanged by default");
        var duplicate=NativeEurMonetaryAllocation.Search(new[]{items[0],items[0]},x=>x.Symbol,x=>x.Net,(_,_)=>true,8,Utility);
        check(duplicate.Items.Length==1,"marginal search cannot finance the same symbol twice");
    }
}
