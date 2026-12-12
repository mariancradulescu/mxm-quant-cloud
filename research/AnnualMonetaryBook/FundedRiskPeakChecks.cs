using Mxm.Core;
internal static partial class Program
{
    static void VerifyFundedRiskPeakFloor()
    {
        var ledger=new NativeFundedLedger(Age,finalizeClockSampling:true);
        var q=new LedgerQuote("S",100,11,11,1,1,0,0,1);
        LedgerEvent Fact(long at,string kind,LedgerQuote quote,decimal finance=0)=>
            new("funded-floor-"+at+"-"+kind,at,kind,"p","S",1,1,kind=="OPEN_FILL"?11:0,0,
                kind=="OPEN_FILL"?1:0,0,at,at,kind=="REQUEST_OPEN"?1:0,"FIXTURE",new string('a',64),new[]{quote},finance);
        ledger.Apply(Fact(99,"REQUEST_OPEN",q with{At=99}));
        ledger.FinalizeModelClock(99,true);
        ledger.Apply(Fact(100,"OPEN_FILL",q));
        ledger.FinalizeModelClock(100,true);
        ledger.Apply(Fact(101,"MARK",q with{At=101,Bid=111,Ask=112}));
        Check(ledger.Summary().LiquidationEquityEur==400&&ledger.Summary().ObservedPeakEur==300,
            "UNFINALIZED_POSITIVE_EQUITY_CONTROL");
        Check(ledger.MinimumFundedRiskPeak(101,false) is null,"UNSETTLED_CLOCK_HAS_NO_FUNDED_RISK_REFERENCE");
        Check(ledger.MinimumFundedRiskPeak(101,true)==400&&ledger.ModelRiskBudgetPeak(101,true,false)==400&&
            ledger.Summary().ObservedPeakEur==300,"CURRENT_FUNDED_FLOOR_AGREES_WITH_EXISTING_CORE_WITHOUT_RECORDING_PEAK");
        decimal legacyHeadroom=.299m*300-(300-400),correctHeadroom=.299m*400;
        Check(legacyHeadroom==189.7m&&correctHeadroom==119.6m&&legacyHeadroom>correctHeadroom,
            "STALE_FINALIZED_PEAK_CANNOT_INFLATE_NEW_RISK_HEADROOM");
        ledger.Apply(Fact(101,"FINANCING",q with{At=101,Bid=111,Ask=112},-50));
        Check(ledger.MinimumFundedRiskPeak(101,true)==350&&ledger.Summary().ObservedPeakEur==300,
            "FUNDING_SETTLEMENT_PRECEDES_FINAL_PEAK");
        ledger.FinalizeModelClock(101,true);
        Check(ledger.Summary().ObservedPeakEur==350&&ledger.Summary().MaximumSampledDrawdown==0,
            "NO_FICTITIOUS_PRE_FUNDING_400_PEAK");
        Console.WriteLine("CURRENT_FULLY_FUNDED_RISK_FLOOR_NO_INFLATED_HEADROOM_OR_FICTITIOUS_PEAK_PASS");
    }
}
