using Mxm.Core;
using System.Text.Json;

internal static partial class Program
{
    record FundingProof(LedgerEvent[] Events,int Cut,string PrefixCheckpoint,LedgerSummary Expected,string FinalCheckpoint);
    static int FundingChargeProof(string phase,string path)
    {
        if(phase=="seed")
        {
            var book=new NativeFundedLedger(Age);var events=new List<LedgerEvent>();
            string hash=new('a',64),terms=new('b',64);int n=0;
            LedgerEvent Fact(long at,string kind,string id="p",string symbol="S",decimal units=10m,decimal signed=0m)=>
                new("charge-proof-"+(++n),at,kind,id,symbol,1,units,kind is "OPEN_FILL" or "CLOSE_FILL"?10m:0m,
                    0m,kind=="OPEN_FILL"?1m:0m,0m,at,at,kind.StartsWith("REQUEST")?1:0,
                    "FIXTURE",hash,new[]{new LedgerQuote("S",at,10,10,1,1,0,0,1),
                        new LedgerQuote("T",at,10,10,1,1,0,0,1)},signed);
            void Apply(LedgerEvent e){book.Apply(e);events.Add(e);}
            LedgerEvent Due(long at,long charge,string id="p",decimal units=10)=>Fact(at,NativeFundedLedger.FundingChargeDueKind,id,units:units) with
                {FundingChargeAt=charge,CalibratedThrough=charge,FundingTermsSha256=terms,Reason="CONTRACT_CHARGE_OPERANDS_UNKNOWN"};
            LedgerEvent Settle(long at,long charge,decimal value,string id="p",decimal units=10)=>Fact(at,NativeFundedLedger.FundingChargeSettlementKind,id,units:units,signed:value) with
                {FundingChargeAt=charge,CalibratedThrough=charge,FundingTermsSha256=terms,Reason="CONDITIONAL_CONTRACT_CHARGE_SETTLEMENT"};
            void Refuse(LedgerEvent e,string label)
            {
                string before=book.Checkpoint();bool rejected=false;
                try{book.Apply(e);}catch(ArgumentException){rejected=true;}catch(InvalidOperationException){rejected=true;}
                Check(rejected&&book.Checkpoint()==before,"FUNDING_CHARGE_NEGATIVE_"+label);
            }
            Apply(Fact(100,"REQUEST_OPEN"));Apply(Fact(101,"OPEN_FILL"));
            Apply(Fact(102,"REQUEST_OPEN","t","T",1));
            Apply(Due(110,110));Apply(Due(111,110));
            Check(book.FundingChargeSnapshot().Length==1&&book.FundingChargeSnapshot()[0].UnknownWitnesses.Length==2&&
                !book.FundingChargeAuthorityKnown&&book.Summary().LiquidationEquityEur is null,"UNIQUE_DEBT_HISTORY_AND_EQUITY");
            Refuse(Fact(112,"OPEN_FILL","t","T",1),"PENDING_OPEN_GUARD");
            Refuse(Fact(112,"REQUEST_OPEN","new","T",1),"NEW_ADMISSION_GUARD");
            Refuse(Due(112,110) with{FundingTermsSha256=new string('c',64)},"CONTRACT_CONFLICT");
            Apply(Fact(113,"REQUEST_CLOSE",units:4) with{Reason=NativeRemainingReductionExecution.Reason});
            Apply(Fact(114,"CLOSE_FILL",units:4) with{Reason=NativeRemainingReductionExecution.Reason});
            string prefix=book.Checkpoint();int cut=events.Count;
            Apply(Settle(115,110,-1m));
            Check(book.FundingChargeAuthorityKnown&&book.Summary().CashEur==299m&&book.Summary().LiquidationEquityEur==299m&&
                book.ReconciledFragments("p",115).Single().SignedLateFundingEur==-.4m&&
                book.ClosedFundingSettlements().Single().SignedDeltaEur==-1m,"POST_REDUCE_EXACT_ALLOCATION");
            Refuse(Settle(116,110,-1m),"DIFFERENT_EVENT_ID_SAME_CHARGE");
            Refuse(Settle(116,110,-2m),"CONTRADICTORY_AMOUNT");
            Refuse(Settle(116,110,-1m) with{AvailableAt=117},"FUTURE_AVAILABILITY");
            Apply(Fact(116,"OPEN_FILL","t","T",1));
            Apply(Fact(117,"REQUEST_CLOSE",units:6));Apply(Fact(118,"CLOSE_FILL",units:6));
            Apply(Fact(119,"REQUEST_CLOSE","t","T",1));Apply(Fact(120,"CLOSE_FILL","t","T",1));
            Apply(Fact(130,"REQUEST_OPEN","x",units:3));Apply(Fact(131,"OPEN_FILL","x",units:3));
            Apply(Due(140,140,"x",3));Apply(Fact(141,"REQUEST_CLOSE","x",units:3));Apply(Fact(142,"CLOSE_FILL","x",units:3));
            Check(!book.FundingChargeAuthorityKnown&&book.Summary().OpenPositions==0,"CLOSED_DEBT_IS_RETAINED");
            Apply(Settle(150,140,.37m,"x",3));
            Apply(Fact(160,"REQUEST_OPEN","z",units:1));Apply(Fact(161,"OPEN_FILL","z",units:1));
            Apply(Due(170,170,"z",1));Apply(Settle(171,170,0m,"z",1));
            Apply(Fact(172,"REQUEST_CLOSE","z",units:1));Apply(Fact(173,"CLOSE_FILL","z",units:1));
            Check(book.Summary().CashEur==299.37m&&book.Summary().ClosedNetEur==-.63m&&book.Summary().CompleteRoundTrips==4&&
                book.FundingChargeSnapshot().Length==3&&book.FundingChargeSnapshot().Sum(x=>x.UnknownWitnesses.Length)==4&&
                book.ReconciledFragments("p",173).Sum(x=>x.SignedLateFundingEur)==-1m,"FINAL_CASH_FUNDING_AND_EPISODE_IDENTITY");
            foreach(var e in events)book.Apply(e);
            Write(path,new FundingProof(events.ToArray(),cut,prefix,book.Summary(),book.Checkpoint()));
            Console.WriteLine("FUNDING_CHARGE_DEDUPLICATION_PARTIAL_FULL_CLOSE_REACTIVATION_NEGATIVE_CONTROLS_PASS");
            return 0;
        }
        Check(phase is "restore" or "rebuild","FUNDING_PROOF_PHASE");
        var proof=Read<FundingProof>(path);var reconstructed=new NativeFundedLedger(Age);
        if(phase=="restore")
        {
            reconstructed=NativeFundedLedger.Restore(proof.PrefixCheckpoint);
            Check(!reconstructed.FundingChargeAuthorityKnown&&reconstructed.FundingChargeSnapshot().Single().UnknownWitnesses.Length==2,
                "FRESH_PROCESS_RESTORES_ACTIVE_DEBT_AND_HISTORY");
            foreach(var e in proof.Events.Skip(proof.Cut))reconstructed.Apply(e);
        }
        else foreach(var e in proof.Events)reconstructed.Apply(e);
        Check(reconstructed.Summary()==proof.Expected&&reconstructed.Checkpoint()==proof.FinalCheckpoint,
            "FRESH_PROCESS_EXACT_FUNDING_CASH_PEAK_CHAIN_PARITY");
        var restarted=NativeFundedLedger.Restore(reconstructed.Checkpoint());
        foreach(var e in proof.Events)restarted.Apply(e);
        Check(restarted.Checkpoint()==proof.FinalCheckpoint,"FRESH_PROCESS_DUPLICATE_EVENTS_NO_SECOND_DEBIT");
        Write(path+"."+phase+".json",new{Schema="MXM_FUNDING_CHARGE_FRESH_PROCESS_PROOF_V1",Phase=phase,Passed=true,
            Summary=restarted.Summary(),Charges=restarted.FundingChargeSnapshot(),EventCount=proof.Events.Length,
            FreshProcess=true,OriginalLocalBookRequired=false,CheckpointRequired=phase=="restore",
            SyntheticEvidence=true,ActualBrokerHistoryReconstructionCertified=false,ProductStatelessCertified=false,
            NativeWorkerExecuted=false,RealCredentialsUsed=false,Orders=0,CloudActivated=false});
        Console.WriteLine("FUNDING_CHARGE_FRESH_PROCESS_"+phase.ToUpperInvariant()+"_PASS");return 0;
    }
}
