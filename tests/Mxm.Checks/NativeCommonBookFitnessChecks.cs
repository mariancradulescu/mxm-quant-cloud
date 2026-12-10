using Mxm.Core;

internal static class NativeCommonBookFitnessChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000;
        long from=DateTimeOffset.Parse("2026-11-02T00:00:00Z").ToUnixTimeMilliseconds(),to=from+14*day;
        var book=new LedgerSummary(342m,342m,0m,342m,342m,0m,0,0,42,42m,false,new string('a',64));
        var trips=Enumerable.Range(0,42).Select(i=>new Ucp1Episode("p"+i,i%2==0?"EURUSD":"XAUUSD","F",1,
            from+i/21*7*day+1,from+i/21*7*day+1000+i,1m,1m,2m,1m,1m,2m,-1m,"MODEL",false)).ToArray();
        var path=Enumerable.Range(0,(int)((to-from)/300_000)).Select(i=>
            new Ucp1CurvePoint(from+i*300_000L,i==0?300m:342m,i==0?300m:342m,0m,0,0,
                trips.Count(x=>x.CloseAt<=from+i*300_000L))
                {PlannedAggregateRiskEur=0m}).ToArray();
        var input=new NativeCommonBookFitnessInput(300m,book,path,trips,new[]{"XAUUSD","EURUSD"},true,true,0);
        var request=new NativeCommonBookFitnessRequest(from,to,new[]{"EURUSD","XAUUSD"});
        NativeCommonBookFitnessReceipt Eval(NativeCommonBookFitnessInput row)=>NativeCommonBookFitness.Evaluate(row,request);
        var ok=Eval(input);
        check(ok.SearchEligible&&ok.Score==42d&&!ok.NativePlatformStatisticsUsed,
            "custom fitness ranks the single common EUR300 liquidation book rather than native cTrader statistics");
        check(!ok.ContinuousDrawdownCertified&&!ok.IndependentConfirmation&&!ok.Promoted,
            "an eligible conditional search score cannot certify continuous risk or independent confirmation");
        check(ok.CompleteIsoWeeks.Count==2&&ok.CompleteIsoWeeks.Values.All(x=>x==21),
            "HARD21 evaluates every complete ISO week of the explicit interval");
        check(ok.PathCoverage is {ExpectedClocks:4032,MissingClocks:0,OffGridOrOutsideClocks:0},
            "all declared five-minute decision clocks are evidenced, including the interior");
        using(var legacy=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(ok)))
        {
            check(!legacy.RootElement.TryGetProperty("ResearchDiagnostics",out _)&&
                legacy.RootElement.TryGetProperty("PathCoverage",out _),
                "the strict legacy V1 receipt schema is unchanged");
        }
        check(System.Text.Json.JsonSerializer.Serialize(ok.ResearchDiagnostics).Contains("QualificationUnchanged"),
            "research diagnostics have a separate serializable receipt");
        var endpoints=Eval(input with {Curve=new[]{path[0],path[^1]}});
        check(!endpoints.SearchEligible&&endpoints.PathCoverage?.MissingClocks==4030,
            "correct ordered endpoints cannot hide thousands of missing interior equity clocks");
        var hole=Eval(input with {Curve=path.Where((_,i)=>i!=2016).ToArray()});
        check(!hole.SearchEligible&&hole.PathCoverage?.MissingClocks==1,
            "an interior missing equity clock is counted and rejects the objective");
        var offGrid=Eval(input with {Curve=path.Select((p,i)=>i==2016?p with {At=p.At+1}:p).ToArray()});
        check(!offGrid.SearchEligible&&offGrid.PathCoverage is {MissingClocks:1,OffGridOrOutsideClocks:1},
            "a nearby off-grid point cannot fill a registered clock");
        var duplicate=Eval(input with {Curve=path.Concat(new[]{path[0]}).ToArray()});
        check(!duplicate.SearchEligible&&duplicate.PathCoverage is {DuplicateClocks:1,StrictlyOrdered:false},
            "duplicates and unordered marks cannot inflate path coverage");
        var shifted=NativeCommonBookFitness.Evaluate(input with {Curve=path.Select(p=>p with {At=p.At+15000,Completed=trips.Count(x=>x.CloseAt<=p.At+15000)}).ToArray()},
            request with {DecisionOffsetMs=15000});
        check(shifted.SearchEligible&&shifted.PathCoverage?.MissingClocks==0,
            "the EUR adapter's actual fifteen-second clock offset is explicitly registered");
        var missingWeek=Eval(input with {Trips=trips.Take(21).ToArray()});
        check(missingWeek.Score==double.MinValue&&missingWeek.ResearchDiagnostics is
            {CompleteIsoWeekCount:2,WeeksBelowHard21:1,AdditionalRoundTripsToMeetCompleteWeekCounts:21},
            "rejected fitness retains diagnostic complete-week shortfall without making it eligible");
        var riskBoundary=Eval(input with {Book=book with {MaximumSampledDrawdown=.30m}});
        check(riskBoundary.Score==double.MinValue&&riskBoundary.ResearchDiagnostics is
            {SampledDrawdownAtOrAboveLimit:true,SampledDrawdownExcessAboveLimit:0m},
            "strict drawdown boundary stays rejected even when numerical excess is zero");
        check(!Eval(input with {InitialCapitalEur=0m}).SearchEligible,
            "invalid zero initial capital is rejected without using a fictitious drawdown denominator");
        check(!missingWeek.SearchEligible&&missingWeek.CompleteIsoWeeks.Values.Contains(0),
            "a zero-trade full week cannot disappear from the HARD21 denominator");
        check(!Eval(input with {Book=book with {MaximumSampledDrawdown=.30m}}).SearchEligible,
            "even high monetary profit cannot offset drawdown equal to the OWNER limit");
        var unknown=path.Select((p,i)=>i==0?p with {EquityEur=null}:p).ToArray();
        check(!Eval(input with {Curve=unknown}).SearchEligible,"unknown floating valuation cannot receive favorable custom fitness");
        check(!Eval(input with {HistoricalFinancingKnown=false}).SearchEligible,
            "unverified historical financing cannot silently be treated as zero cost");
        check(!Eval(input with {HeldPendingAndFillRevalidation=false}).SearchEligible,
            "a profitable book without demonstrated pending and fill protections is rejected");
        check(!Eval(input with {InitialCapitalEur=200m}).SearchEligible,"a historical EUR200 domain cannot masquerade as the common EUR300 book");
        check(!Eval(input with {ObservedSymbols=new[]{"EURUSD"}}).SearchEligible,
            "single-symbol history does not demonstrate the declared multi-asset portfolio");
        var incomplete=NativeCommonBookFitness.Evaluate(input,request with {To=to+day});
        check(!incomplete.SearchEligible,"a truncated terminal path cannot optimize against a larger declared interval");
        var pending=path.Select((p,i)=>i==1?p with {Pending=1}:p).ToArray();
        check(!Eval(input with {Curve=pending}).SearchEligible,"pending margin is unknown rather than omitted when no financial reserve evidence exists");
        var risk=path.Select((p,i)=>i==1?p with {UsedMarginEur=250m}:p).ToArray();
        check(!Eval(input with {Curve=risk}).SearchEligible,"common committed margin retains the OWNER seventy-percent gate");
        check(!Eval(input with {SourceUnknownClocks=1}).SearchEligible,"source gaps remain distinct from positive realized monetary statistics");
        check(!Eval(input with {Trips=trips.Concat(new[]{trips[0]}).ToArray()}).SearchEligible,
            "duplicate episode identities cannot inflate HARD21");
        var wrongLedger=Eval(input with {Book=book with {CompleteRoundTrips=41}});
        check(!wrongLedger.SearchEligible&&wrongLedger.Rejections.Contains("COMPLETED_EPISODE_LEDGER_COUNT_MISMATCH"),
            "an episode roster cannot inflate HARD21 beyond the common ledger's fully completed trips");
        var wrongClock=Eval(input with {Curve=path.Select((p,i)=>i==1?p with {Completed=42}:p).ToArray()});
        check(!wrongClock.SearchEligible&&wrongClock.Rejections.Contains("COMPLETED_EPISODE_CLOCK_COUNT_MISMATCH"),
            "future or partial closure counts cannot be credited at an earlier sampled clock");
        var offUniverse=Eval(input with {Trips=trips.Select((p,i)=>i==0?p with {Symbol="UNREGISTERED"}:p).ToArray()});
        check(!offUniverse.SearchEligible&&offUniverse.Rejections.Contains("INVALID_OR_UNKNOWN_FINANCED_EPISODES"),
            "unregistered instruments cannot supply common-book HARD21 trades");
        var zeroVolume=Eval(input with {Trips=trips.Select((p,i)=>i==0?p with {Units=0m}:p).ToArray()});
        check(!zeroVolume.SearchEligible&&zeroVolume.Rejections.Contains("INVALID_OR_UNKNOWN_FINANCED_EPISODES"),
            "a zero-volume label is not a funded completed episode");
        check(ok.ConditionalClosedGrossEur==84m&&ok.ConditionalClosedNetEur==42m,
            "gross opportunity reward and reconciled closed net remain distinct from liquidation objective");
    }
}
