using Mxm.Core;

internal static class NativeCommonBookFitnessChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long day=86_400_000;
        long from=DateTimeOffset.Parse("2026-11-02T00:00:00Z").ToUnixTimeMilliseconds(),to=from+14*day;
        var book=new LedgerSummary(342m,342m,0m,342m,342m,0m,0,0,42,42m,false,new string('a',64));
        var path=new[]{new Ucp1CurvePoint(from,300m,300m,0m,0,0,0){PlannedAggregateRiskEur=0m},
            new Ucp1CurvePoint(to-300_000,342m,342m,0m,0,0,42){PlannedAggregateRiskEur=0m}};
        var trips=Enumerable.Range(0,42).Select(i=>new Ucp1Episode("p"+i,i%2==0?"EURUSD":"XAUUSD","F",1,
            from+i/21*7*day+1,from+i/21*7*day+1000+i,1m,1m,2m,1m,1m,2m,-1m,"MODEL",false)).ToArray();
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
        var missingWeek=Eval(input with {Trips=trips.Take(21).ToArray()});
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
        var risk=path.Select((p,i)=>i==1?p with {PlannedAggregateRiskEur=20m}:p).ToArray();
        check(!Eval(input with {Curve=risk}).SearchEligible,"aggregate committed stop risk retains the existing five-percent gate");
        check(!Eval(input with {SourceUnknownClocks=1}).SearchEligible,"source gaps remain distinct from positive realized monetary statistics");
        check(!Eval(input with {Trips=trips.Concat(new[]{trips[0]}).ToArray()}).SearchEligible,
            "duplicate episode identities cannot inflate HARD21");
        check(ok.ConditionalClosedGrossEur==84m&&ok.ConditionalClosedNetEur==42m,
            "gross opportunity reward and reconciled closed net remain distinct from liquidation objective");
    }
}
