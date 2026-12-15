using Mxm.Core;

internal static class NativePrequentialOpportunityChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000L;
        var options=new NativeOpportunitySourceOptions(2,2,0m,0m,0m);
        NativeOpportunitySourceOutcome Row(int i,decimal net=1m)=>new("S0",i.ToString(),i%2==0?"X":"Y","F",1,
            (i+1)*day,(i+1)*day+1,(i+1)*day+2,net+1m,net,1m);
        var rows=Enumerable.Range(0,30).Select(i=>Row(i,i<15?1m:-2m)).ToArray();
        var model=new NativePrequentialOpportunitySources("S0",options);
        var mature=rows.OrderBy(r=>r.AvailableAt).ThenBy(r=>r.Id,StringComparer.Ordinal).ToArray();int cursor=0;
        foreach(var row in rows)
        {
            while(cursor<mature.Length&&mature[cursor].AvailableAt<row.DecisionAt)model.Observe(mature[cursor++]);
            model.Predict(new(row.Id,row.Symbol,row.Family,row.Side,row.DecisionAt),true);
        }
        while(cursor<mature.Length)model.Observe(mature[cursor++]);
        var q=new NativeOpportunitySourceQuery("next","X","F",1,32*day);
        var p=model.Predict(q)!;
        var rebuilt=NativePrequentialOpportunitySources.Rebuild("S0",rows,31*day,options).Predict(q)!;
        check(p==rebuilt,"prequential monetary predictions rebuild exactly from mature history without previous local state");
        check(p.Adaptive.Source=="FAMILY_RECENT7"&&p.Adaptive.Payoff.NetMeanEur<0m,
            "past paired forecast errors adapt to reversal of economic reward instead of permanently selecting one information horizon");
        var expired=model.Predict(q with{Id="expired",At=100*day})!;
        check(expired.Adaptive.Source is not ("FAMILY_RECENT7" or "FAMILY_RECENT28")&&
            expired.Adaptive.Payoff.Cohort=="PREQUENTIAL_MONETARY/"+expired.Adaptive.Source,
            "expired source cannot retain its winning label while using the pooled baseline's actual forecast");
        // A symbol that appears only once cannot provide a local forecast;
        // unsupported current sources remain distinct from zero loss.
        var absent=model.Predict(q with{Id="unseen-symbol",Symbol="NEVER_OBSERVED",At=100*day})!;
        check(absent.Adaptive.Source=="FAMILY_ALL"&&absent.Adaptive.Payoff==absent.Baseline.Payoff,
            "no currently supported adaptive source retains authority over the common baseline");
        var sparse=Enumerable.Range(0,8).Select(i=>Row(i) with{DecisionAt=(i+1)*20*day,
            ClosedAt=(i+1)*20*day+1,AvailableAt=(i+1)*20*day+2}).ToArray();
        var sparsePrediction=NativePrequentialOpportunitySources.Rebuild("S0",sparse,161*day,options)
            .Predict(q with{At=162*day})!;
        check(sparsePrediction.Adaptive.Source=="FAMILY_ALL"&&sparsePrediction.Adaptive.PairedLabels==sparsePrediction.Baseline.PairedLabels,
            "unsupported short-window forecasts cannot create an artificial zero-error adaptive winner");
        var localScope=model.Predict(q with{Id="local-scope",Symbol="X",At=100*day})!;
        check(localScope.Adaptive.Source!="SYMBOL_ALL"||
            localScope.Adaptive.FeedbackScope=="QUERY_SYMBOL_ONLY"&&localScope.Adaptive.PairedLabels<=rows.Count(x=>x.Symbol=="X"),
            "local model feedback is bound to the queried symbol");
        var poison=rows.Concat(new[]{Row(31,999999m)});
        check(NativePrequentialOpportunitySources.Rebuild("S0",poison,31*day,options).Predict(q)==p,
            "an unavailable future outcome cannot change rebuilt monetary forecasts or selected source");
        bool rejected=false;
        try{model.Predict(q with {At=rows[^1].AvailableAt});}catch(ArgumentException){rejected=true;}
        check(rejected,"equal-clock outcomes cannot enter a current monetary forecast");
        rejected=false;
        try{model.Observe(Row(32) with {Domain="S2"});}catch(ArgumentException){rejected=true;}
        check(rejected,"different cost scenario and alternative book domains cannot share feedback");
        rejected=false;
        try{model.Observe(rows[^1]);}catch(ArgumentException){rejected=true;}
        check(rejected,"a matured monetary episode is counted once");
        var delayed=Enumerable.Range(0,2).Select(i=>Row(i) with{AvailableAt=30*day}).ToArray();
        var delayedCorrect=NativePrequentialOpportunitySources.Rebuild("S0",delayed,30*day,options)
            .Predict(q with{Id="delayed",At=31*day});
        var delayedLegacy=NativePrequentialOpportunitySources.Rebuild("S0",delayed,30*day,options with{UseReleaseDayForLegacyComparison=true})
            .Predict(q with{Id="delayed",At=31*day});
        check(delayedCorrect is not null&&delayedCorrect.Baseline.Payoff.ObservationDays==2&&
            delayedCorrect.Baseline.Payoff.LatestEconomicOriginAt==2*day&&
            delayedCorrect.Baseline.Payoff.LatestEligibleObservationAt==30*day&&delayedLegacy is null,
            "late released old opportunities retain economic day and knowledge clocks separately");
        var separate=delayed.Select((x,i)=>x with{AvailableAt=(29+i)*day}).ToArray();
        var oldOnly=NativePrequentialOpportunitySources.Rebuild("S0",separate,30*day,options).Predict(q with{At=31*day})!;
        check(oldOnly.Adaptive.Source is not ("FAMILY_RECENT7" or "FAMILY_RECENT28")&&
            oldOnly.Baseline.Payoff.LatestEconomicOriginAt==2*day,
            "recovered old opportunities cannot masquerade as recent market observations");
        var constant=Enumerable.Range(0,12).Select(i=>Row(i)).ToArray();
        var tie=NativePrequentialOpportunitySources.Rebuild("S0",constant,20*day,options).Predict(q)!;
        check(tie.Adaptive.Source=="FAMILY_ALL","redundant sources preserve the pooled baseline on exact loss ties");
        check(p.Adaptive.LatestFeedbackAt<q.At&&p.Adaptive.Payoff.LatestEligibleObservationAt<q.At,
            "both forecast support and adaptive feedback precede the algorithmic present");
        var pure=options with {Objective="ECONOMIC_REGRET"};
        check(NativePrequentialOpportunitySources.Rebuild("S0",rows,31*day,pure).Predict(q)==
            NativePrequentialOpportunitySources.Rebuild("S0",rows.Reverse(),31*day,pure).Predict(q),
            "economic-regret feedback rebuild is deterministic across source enumeration order");
        var action=options with {Objective="ACTION_CONDITIONAL_REGRET"};
        var sameAction=NativePrequentialOpportunitySources.Rebuild("S0",constant,20*day,action).Predict(q)!;
        check(sameAction.Adaptive.Source=="FAMILY_ALL",
            "same lower-gate actions cannot manufacture evidence of an incremental decision advantage");
        foreach(bool opening in new[]{false,true})
        {
            var reversal=Enumerable.Range(0,30).Select(i=>Row(i,
                opening?(i<20?-4m:1m):(i<20?4m:-1m))).ToArray();
            var modelAction=NativePrequentialOpportunitySources.Rebuild("S0",reversal,31*day,action);
            var candidate=modelAction.Predict(q)!;
            check(candidate.Adaptive.Source=="FAMILY_RECENT7"&&
                candidate.Adaptive.FeedbackScope.EndsWith(opening?"/WAIT_TO_OPEN":"/OPEN_TO_WAIT",StringComparison.Ordinal)&&
                candidate.Adaptive.PairedLabels>=2&&candidate.Adaptive.PairedLabels<candidate.Baseline.PairedLabels&&
                candidate.Adaptive.LatestFeedbackAt<q.At,
                "directional matured lower-gate disagreements can support either economic opening or abstention, not agreements");
            check(candidate==NativePrequentialOpportunitySources.Rebuild("S0",reversal.Reverse(),31*day,action).Predict(q),
                "directional feedback reconstructs exactly without local state");
            var future=reversal.Append(Row(32,999m));
            check(candidate==NativePrequentialOpportunitySources.Rebuild("S0",future,31*day,action).Predict(q),
                "future outcomes cannot influence action-conditioned selection");
        }
        var rescaled=rows.Select(r=>r with {RiskEur=2m*r.RiskEur,GrossEur=2m*r.GrossEur,NetEur=2m*r.NetEur});
        check(NativePrequentialOpportunitySources.Rebuild("S0",rescaled,31*day,options).Predict(q)==p,
            "normalization respects each authentic label risk and does not change predictions under proportional monetary rescaling");
    }
}
