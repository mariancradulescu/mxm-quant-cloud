using Mxm.Core;
static class Program
{
    static void Check(bool b,string error){if(!b)throw new Exception(error);}
    public static int Main()
    {
        const long day=86400000L;
        var terms=new NativeObservedContractTerms("S","USD",100*day,1,1,100,1,4,0,1,0,"USD",0,
            0,-1m,2m,2,24,0,3,false,0);
        var scenario=new NativeResearchMonetaryScenario(new string('a',64),new string('b',64),101*day,day,10*day,terms);
        Check(NativeBrokerContractCosts.ObservedDailySwapChargeClocks(terms,day,2*day,1,1,false) is null,"ORIGINAL_HISTORICAL_GUARD_RETAINED");
        var amount=NativeBrokerContractCosts.DeclaredResearchSwapEur(scenario,day+1,2*day,1,2,false,0,2,2,
            _=>new(100,new(.8m,.9m,Array.Empty<string>())),day+1);
        Check(amount==0m,"DECLARED_WEEKEND_EXCLUDED");
        amount=NativeBrokerContractCosts.DeclaredResearchSwapEur(scenario,4*day+1,5*day,1,2,false,0,2,2,
            _=>new(100,new(.8m,.9m,Array.Empty<string>())),4*day+1);
        Check(amount==-.02m,"DIRECTIONAL_SWAP_DEBIT_AND_ACCOUNT_ROUNDING");
        amount=NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(scenario,4*day+1,5*day,1,2,false,0,2,2,
            clock=>new(clock,new(100,new(.8m,.9m,Array.Empty<string>()))),4*day+1);
        Check(amount==-.02m,"OBSERVED_CHARGE_CLOCK_NONZERO_DEBIT");
        amount=NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(scenario,4*day+1,5*day,1,2,false,0,2,2,
            clock=>new(clock+1,new(100,new(.8m,.9m,Array.Empty<string>()))),4*day+1);
        Check(amount is null,"LATER_RATE_CANNOT_SETTLE_EARLIER_CHARGE");
        amount=NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(scenario,4*day+1,5*day,1,2,false,0,2,2,
            _=>null,4*day+1);
        Check(amount is null,"MISSING_CHARGE_CLOCK_IS_UNKNOWN_NOT_ZERO");

        Check(terms.ObservedAtUtcMs==100*day&&!terms.HistoricalTariffContinuityCertified,"CAPTURED_TIME_NOT_REWRITTEN");
        Check(NativeBrokerContractCosts.DeclaredResearchSwapClocks(scenario,day,2*day,1,1,null,day) is null,"UNKNOWN_SWAPFREE_NOT_ZERO");
        bool refused=false;try{scenario.Validate(10*day,1);}catch(ArgumentException){refused=true;}
        Check(refused,"REGISTERED_WINDOW_ENFORCED");
        var cost=NativeBrokerContractCosts.DeclaredResearchQuote(scenario,new(day+1,100,101,.8m,.9m,.9m,null,20,2,0));
        Check(!cost.HistoricalExecutionCertified&&cost.EvidenceLevel==NativeResearchMonetaryScenario.Domain,"CONDITIONAL_AUTHORITY_EXPLICIT");
        Console.WriteLine("DECLARED_MONETARY_SCENARIO_HISTORICAL_GUARD_FUNDING_DIRECTION_SCOPE_PASS");
        return 0;
    }
}
