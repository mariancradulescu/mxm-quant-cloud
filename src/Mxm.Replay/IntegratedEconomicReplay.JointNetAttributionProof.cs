using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    public static int NetAttributionProof()
    {
        JointNetProof();
        if(NEss(new[]{1m,1m,1m,1m})!=4m||NEss(new[]{1m,3m})!=1.6m)
            throw new InvalidDataException("ATTRIBUTION_EFFECTIVE_SUPPORT_LITERAL");
        var state=new NativePartialPriceState("A",10,10m,1m,new decimal?[9]);
        var path=new JPath(state,20,new[]{new JBar(1m,2m,2m)},2m,2m);
        var geometry=JEstimate(new[]{new JWeighted(path,1m)},1,1m,1m);
        var forecast=new NForecast(geometry,1m,0m,0m,0m,0m,0m,1m,0m,1m,1m,24,5,9);
        NRow Row(string symbol)=>new("SYNTHETIC",1,"TEST",symbol,10,state with {Symbol=symbol},forecast,1m,1m,1m,0m,true,"TEST",null,null,null);
        var plans=new[]{
            new NPlan{Id="A",Row=Row("A"),OpenAt=101,FundingThrough=101,CloseRequestedAt=103,Units=1m},
            new NPlan{Id="B",Row=Row("B"),OpenAt=101,FundingThrough=104,CloseRequestedAt=103,Units=1m}};
        var quotes=new[]{new LedgerQuote("A",104,10m,10.1m,1m,1m,0m,0m,1m),
            new LedgerQuote("B",104,10m,10.1m,1m,1m,0m,0m,1m)};
        var ready=NReadyCloses(plans,quotes.ToDictionary(q=>q.Symbol),104);
        if(NFundingReady(plans,0,104)||ready.Length!=2)
            throw new InvalidDataException("FUNDING_UNCERTAINTY_MUST_NOT_PREVENT_UNRELATED_OR_OWN_EXPOSURE_REDUCTION");
        var ledger=new NativeFundedLedger(0);long seq=0;string hash=new string('a',64);
        LedgerEvent Fact(long at,string kind,NPlan p,decimal price=0m)=>new((++seq).ToString(),at,kind,p.Id,p.Row.Symbol,1,1m,price,0m,
            kind=="REQUEST_OPEN"||kind=="OPEN_FILL"?1m:0m,0m,at,at,1,
            kind=="REQUEST_OPEN"?"NATIVE_CONDITIONAL_SELECTION":"SYNTHETIC_NO_ORDERS",hash,
            quotes.Select(q=>q with {At=at}).ToArray()){TracksLateFunding=kind=="REQUEST_OPEN"};
        foreach(var p in plans)ledger.Apply(Fact(100,"REQUEST_OPEN",p));
        foreach(var p in plans)ledger.Apply(Fact(101,"OPEN_FILL",p,10.1m));
        foreach(var p in plans)ledger.Apply(Fact(103,"REQUEST_CLOSE",p));
        foreach(var p in ready)ledger.Apply(Fact(104,"CLOSE_FILL",p,10m));
        if(ledger.Summary().OpenPositions!=0||ledger.Summary().PendingIntents!=0||ledger.Summary().CashEur!=299.8m||
            NFundingReady(Array.Empty<NPlan>(),1,104))
            throw new InvalidDataException("FUNDING_CLOSE_RELEASES_HELD_BUT_UNKNOWN_DEBT_BLOCKS_NEW_RISK");
        var late=new LedgerEvent("late",105,"CLOSED_FUNDING_SETTLEMENT","A","A",1,1m,0m,0m,0m,0m,
            105,104,0,"CONDITIONAL_SCENARIO_FUNDING_MODEL_SETTLEMENT",hash,Array.Empty<LedgerQuote>(),-2m){FundingFromExclusive=101};
        ledger.Apply(late);ledger.Apply(late);
        if(ledger.Summary().CashEur!=297.8m||ledger.Summary().ClosedNetEur!=-2.2m||
            ledger.ReconciledFragments("A",105).Single().NetEur!=-2.1m||!NFundingReady(Array.Empty<NPlan>(),0,105))
            throw new InvalidDataException("FUNDING_LATE_RECONCILIATION_EXACT_AND_IDEMPOTENT");
        if(NPricePolicy("NET_PRIOR")||!NPricePolicy("ENDPOINT_PRIOR_FUND_SEPARATED"))
            throw new InvalidDataException("ATTRIBUTION_OBJECTIVE_AND_REFERENCE_GATES_DISTINCT");
        return 0;
    }
}
