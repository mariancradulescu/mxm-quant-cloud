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
        var fragments=trips.Select(x=>new LedgerClosedFragment(x.PositionId,x.Symbol,x.OpenAt,x.CloseAt,x.Units,
            x.GrossEur,0m,0m,0m,1m,0m,x.NetEur,true,x.ExitReason)).ToArray();
        LedgerEvent Fact(Ucp1Episode x,bool open)=>new(x.PositionId+(open?"/OPEN":"/CLOSE"),open?x.OpenAt:x.CloseAt,
            open?"OPEN_FILL":"CLOSE_FILL",x.PositionId,x.Symbol,x.Side,x.Units,1m,0m,0m,0m,
            open?x.OpenAt:x.CloseAt,0,1,open?"MODEL_OPEN":x.ExitReason,new string('b',64),Array.Empty<LedgerQuote>());
        var fills=trips.SelectMany(x=>new[]{Fact(x,true),Fact(x,false)}).OrderBy(x=>x.At).ToArray();
        var input=new NativeCommonBookFitnessInput(300m,book,path,trips,new[]{"XAUUSD","EURUSD"},true,true,0)
            {ClosedFragments=fragments,ClosedFunding=Array.Empty<LedgerClosedFundingSettlement>(),AppliedFillFacts=fills};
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
        check(!Eval(input with {ClosedFragments=null}).SearchEligible,"no individual ledger witness means no qualification");
        var swapped=trips.Select((x,i)=>i==0?x with{NetEur=2m}:i==1?x with{NetEur=0m}:x).ToArray();
        check(Eval(input with {Trips=swapped}).Rejections.Contains("INDIVIDUAL_EPISODE_LEDGER_MONEY_MISMATCH"),
            "same aggregate profit cannot hide changed individual amounts");
        var forged=trips.Select((x,i)=>i==0?x with{PositionId="forged"}:x).ToArray();
        check(Eval(input with {Trips=forged}).Rejections.Contains("INDIVIDUAL_EPISODE_LEDGER_ROSTER_MISMATCH"),
            "same counts and clocks cannot hide a substituted position identity");
        var wrongDirection=trips.Select((x,i)=>i==0?x with{Side=-1}:x).ToArray();
        check(Eval(input with {Trips=wrongDirection}).Rejections.Contains("INDIVIDUAL_EPISODE_FILL_IDENTITY_MISMATCH"),
            "direction must match the actual ledger fill facts");
        var late=new LedgerClosedFundingSettlement("late",trips[0].PositionId,trips[0].Symbol,1,1m,
            trips[0].OpenAt,trips[0].CloseAt,trips[0].CloseAt+1,trips[0].CloseAt+2,-.25m,new string('c',64));
        check(Eval(input with {ClosedFunding=new[]{late},Book=book with {ClosedNetEur=41.75m,CashEur=341.75m,LiquidationEquityEur=341.75m,FreeMarginEur=341.75m}}).SearchEligible,
            "late funding reconciles separately without rewriting the original episode NET");
        check(Eval(input with {ClosedFunding=new[]{late}}).Rejections.Contains("INDIVIDUAL_LEDGER_CLOSED_NET_MISMATCH"),
            "late funding cannot disappear from the final closed ledger");
        // A terminal held position has one real reduction, not a completed trip.
        var open=Fact(trips[0] with{PositionId="partial",OpenAt=to-2000,Units=2m},true) with{MarginPerUnit=2m};
        var close=Fact(trips[0] with{PositionId="partial",CloseAt=to-1000,Units=1m,ExitReason="REDUCE"},false);
        var partial=new LedgerClosedFragment("partial",open.Symbol,open.At,close.At,1m,3m,0m,0m,0m,1m,0m,2m,false,"REDUCE");
        var mark=new LedgerQuote(open.Symbol,to-1,1m,1m,1m,1m,.5m,0m,2m);
        var held=new LedgerPosition("partial",open.Symbol,1,1m,1m,open.At,0m,2m,0m,mark,0m);
        var terminal=new NativeCommonBookTerminalEvidence(to-1,1000,book.EventChainHash,new[]{held},
            Array.Empty<LedgerEvent>(),new[]{mark},fills.Concat(new[]{open,close}).ToArray());
        var partialInput=input with{Book=book with{OpenPositions=1,ClosedNetEur=44m,CashEur=344m,
                LiquidationEquityEur=343.5m,UsedMarginEur=2m,FreeMarginEur=341.5m},
            ClosedFragments=fragments.Append(partial).ToArray(),TerminalMoney=terminal,
            AppliedFillFacts=fills.Concat(new[]{open,close}).ToArray()};
        var pr=Eval(partialInput);
        check(pr.SearchEligible&&pr.ConditionalClosedGrossEur==87m&&pr.ConditionalClosedNetEur==44m&&
            pr.CompleteIsoWeeks.Values.All(x=>x==21),"partial closure adds actual BRUT and NET, not a HARD21 trip");
        check(Eval(partialInput with{AppliedFillFacts=fills}).Rejections.Contains("ALL_FRAGMENT_FILL_ROSTER_MISMATCH"),
            "partial fragment without actual open and close fills is rejected even when aggregate net matches");
        check(Eval(partialInput with{Book=partialInput.Book with{OpenPositions=0}}).Rejections.Contains("TERMINAL_HELD_FILL_ROSTER_MISMATCH"),
            "a residual position cannot disappear at terminal optimization");
        check(!Eval(partialInput with{TerminalMoney=null}).SearchEligible,
            "a residual count without individual terminal monetary evidence cannot optimize");
        check(Eval(partialInput with{Book=partialInput.Book with{CashEur=342m}}).Rejections.Contains("TERMINAL_CASH_WITH_RESIDUAL_MONEY_MISMATCH"),
            "the original count-only fixture's wrong cash is now rejected despite unchanged complete trips");
        check(!Eval(partialInput with{TerminalMoney=terminal with{Held=new[]{held with{Units=2m}}}}).SearchEligible,
            "same residual count cannot hide a doubled remaining exposure");
        check(!Eval(partialInput with{TerminalMoney=terminal with{Marks=new[]{mark with{At=to-1002}}}}).SearchEligible,
            "terminal conversion and executable marks retain the original one-second freshness rule");
        check(Eval(partialInput with{Book=partialInput.Book with{UsedMarginEur=0m}}).Rejections.Contains("TERMINAL_LIQUIDATION_EQUITY_OR_MARGIN_MISMATCH"),
            "residual contractual margin cannot disappear from terminal objective");
        var financing=open with{EventId="partial/FUNDING",Kind="FINANCING",At=to-500,AvailableAt=to-500,SignedFinancingEur=-.25m};
        var financed=terminal with{Held=new[]{held with{FinancingRemaining=-.25m}},MonetaryFacts=terminal.MonetaryFacts.Append(financing).ToArray()};
        check(Eval(partialInput with{TerminalMoney=financed,Book=partialInput.Book with{CashEur=343.75m,
            LiquidationEquityEur=343.25m,FreeMarginEur=341.25m}}).SearchEligible,
            "posted held financing changes cash and equity without becoming closed episode profit");
        check(!Eval(partialInput with{TerminalMoney=financed}).SearchEligible,
            "a held funding debit cannot be hidden behind unchanged terminal cash");
        var pendingOpen=open with{EventId="pending/REQUEST",PositionId="pending",Kind="REQUEST_OPEN",At=to-1,
            AvailableAt=to-1,Units=200m,MarginPerUnit=2m};
        check(!Eval(partialInput with{Book=partialInput.Book with{PendingIntents=1},
            TerminalMoney=terminal with{Pending=new[]{pendingOpen}}}).SearchEligible,
            "pending commitments are reserved jointly with held margin even beyond the last sampled clock");
        check(Eval(input with{Book=book with{CashEur=343m}}).Rejections.Contains("FLAT_TERMINAL_CASH_OR_EQUITY_MISMATCH"),
            "flat cash identity is not inferred from a positive liquidation score");
        check(Eval(input with{AppliedFillFacts=fills.Append(fills[0]).ToArray()}).Rejections.Contains("ALL_FILL_IDENTITY_OR_INTERVAL_MISMATCH"),
            "duplicate actual fill identity cannot enter optimizer");
        check(ok.ConditionalClosedGrossEur==84m&&ok.ConditionalClosedNetEur==42m,
            "gross opportunity reward and reconciled closed net remain distinct from liquidation objective");
    }
}
