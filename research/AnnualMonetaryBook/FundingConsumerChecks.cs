using Mxm.Core;
internal static partial class Program
{
    static int FundingConsumerProof(string phase,string root,string output)
    {
        Book.VerifyFundingChargeConsumer(phase,root,output);return 0;
    }
    sealed partial class Book
    {
        public static void VerifyFundingChargeConsumer(string phase,string root,string output)
        {
            Check(phase is "seed" or "restore" or "schedule","CONSUMER_PROCESS_PHASE");
            var opened=new List<Book>();const long charge=5*Day,from=Day,until=10*Day;
            string[] symbols={"S","T","EURUSD"};
            EnvironmentData Setup(string folder,long? segment=null,bool unknownSchedule=false)
            {
                Directory.CreateDirectory(folder);
                Write(Path.Combine(folder,"manifest.json"),new Manifest(Study,from,until,101*Day,new string('a',64),new string('b',64),
                    "h1.json",new string('c',64),symbols,segment,segment is null?null:"resume",
                    Policy:"COMPLETE_CYCLE_JOINT_CAPITAL_V2",ReconcileFundingCharges:true));
                Write(Path.Combine(folder,"terms.json"),symbols.Select(symbol=>
                {
                    var c=new NativeObservedContractTerms(symbol,"USD",100*Day,1,1,100,1,4,0,1,0,"USD",0,
                        1,-365m,365m,2,24,unknownSchedule?(int?)null:0,3,false,0);
                    return new Captured(symbol,from,100*Day,new Terms(c,new[]{new Margin(1,1,1)},true,0,false,0,2,2,new string('d',64),"FIXTURE"));
                }).ToArray());
                Write(Path.Combine(folder,"frozen.json"),Array.Empty<Frozen>());
                Write(Path.Combine(folder,"h1.json"),new Input(Array.Empty<NativeSourceSeries>()));
                Write(Path.Combine(folder,"coverage.json"),symbols.SelectMany(symbol=>new[]{"BID","ASK"}.Select(side=>
                    new Coverage(symbol,side,from,new[]{new[]{from,until-1}}))).ToArray());
                return new EnvironmentData(folder);
            }
            void Touch(EnvironmentData env,long at)
            {
                foreach(string symbol in symbols)
                {
                    env.Points[symbol][0].At=env.Points[symbol][1].At=at;
                    env.Points[symbol][0].Value=symbol=="EURUSD"?1.10m:100m;
                    env.Points[symbol][1].Value=symbol=="EURUSD"?1.11m:100.01m;
                }
            }
            try
            {
                string original=Path.Combine(root,"original");
                if(phase=="schedule")
                {
                    var env=Setup(original);
                    var b=new Book("JOINT_CYCLE_MANAGEMENT",env,original,Path.Combine(original,"public"));opened.Add(b);
                    var offer=new Offer("S",1,charge-200,charge+Hour,1,100,1,5,90,110,4,10,1,24,5,from-1);
                    Touch(env,charge-200);b.Event(charge-200,"REQUEST_OPEN","late","S",1,3,reason:"NATIVE_CONDITIONAL_SELECTION");
                    Touch(env,charge-199);var q=env.Quote("S",charge-199)!;
                    b.Event(charge-199,"OPEN_FILL","late","S",1,3,q.Ask,NativeFundedLedger.Fee(q,3,1),q.MarginPerUnit);
                    b.held["late"]=new(offer,charge-199,30m,3m,charge-200,charge-199);
                    Touch(env,charge-5);b.Close(charge-5,b.ledger.PositionSnapshot().Single(),1,"ALTERNATIVE_CAPITAL_PRODUCTIVITY");
                    Touch(env,charge-4);b.Tick(charge-4);
                    Check(b.ledger.PositionSnapshot().Single().Units==2,"CALENDAR_PROOF_PARTIAL_CLOSE_PRECEDES_CHARGE");
                    var beforeUnknown=env.TermsBy["S"];
                    env.TermsBy["S"]=beforeUnknown with{Terms=beforeUnknown.Terms with{Contract=beforeUnknown.Terms.Contract with{SwapTimeUtcMinute=null}}};
                    Touch(env,charge+1);b.Clock(charge+1);Touch(env,charge+2);b.Tick(charge+2);
                    Check(b.fundingGaps.Count==1&&b.deferredFundingCycles.Count==1&&b.ownCycles.Count==0&&
                        b.ledger.PositionSnapshot().Length==0,"UNKNOWN_CALENDAR_PRESERVES_CLOSED_FEEDBACK");
                    var contract=env.TermsBy["S"].Terms.Contract with{SwapTimeUtcMinute=0};
                    env.AcceptFundingSchedule(new("S",charge+10,new string('f',64),contract),charge+10);
                    env.AcceptFundingRecovery(new("S",charge,charge+10,new string('e',64),100m,charge-10,true,
                        new[]{new NativeOriginalFxHop("EURUSD","EUR","USD",charge-10,1.10m,1.11m,true)}),charge+10);
                    var deferred=b.deferredFundingCycles["late"];
                    b.deferredFundingCycles["late"]=deferred with{Holding=deferred.Holding with{InitialRiskEur=null}};
                    Touch(env,charge+10);b.Clock(charge+10);
                    var debt=b.ledger.FundingChargeSnapshot().Single();
                    Check(debt.Units==2&&debt.SignedDeltaEur==-1.82m&&b.fundingGaps.Count==0&&
                        b.resolvedFundingWindows.Count==1&&b.CurrentFundingKnown&&b.unknownFunding==1,
                        "CALENDAR_RECOVERY_RECONSTRUCTS_POST_REDUCE_POST_CLOSE_EXPOSURE_ONCE");
                    Check(b.deferredFundingCycles.Count==1&&b.ownCycles.Count==0,"FAILED_LABEL_REBUILD_MUST_REMAIN_DEFERRED");
                    b.deferredFundingCycles["late"]=deferred;
                    Touch(env,charge+11);b.Clock(charge+11);
                    Check(b.ownCycles.Count==1&&b.deferredFundingCycles.Count==0&&
                        b.ownCycles[0].SignedFinancingEur==-1.82m&&b.ownCycles[0].AvailableAt==charge+11,
                        "CALENDAR_FEEDBACK_WAITED_FOR_ALL_MONETARY_AND_LABEL_AUTHORITIES");
                    decimal calendarCash=b.ledger.Summary().CashEur;b.MonthlyRestore(charge+11);
                    Touch(env,charge+12);b.Clock(charge+12);
                    Check(b.ledger.Summary().CashEur==calendarCash&&b.ownCycles.Count==1&&b.resolvedFundingWindows.Count==1,
                        "CALENDAR_REPEATED_WINDOW_NO_DUPLICATE_CASH_OR_LABEL");
                    Write(output,new{Schema="MXM_UNKNOWN_CALENDAR_RECOVERY_CONSUMER_V1",Passed=true,SyntheticEvidence=true,
                        HistoricalWitnesses=1,ResolvedWindows=1,ChargeUnits=2,SignedChargeEur=-1.82m,
                        PartialCloseBeforeCharge=true,SettlementAfterFullClose=true,IneligibleDeferredFeedbackRetained=true,
                        SampledAndContinuousRiskUnchanged=true,ProductStatelessCertified=false,Orders=0,CloudActivated=false});
                    Console.WriteLine("UNKNOWN_CALENDAR_TO_DISTINCT_CHARGE_POST_REDUCE_POST_CLOSE_DEFERRED_FEEDBACK_PASS");
                    return;
                }
                if(phase=="seed")
                {
                var env=Setup(original);
                var b=new Book("JOINT_CYCLE_MANAGEMENT",env,original,Path.Combine(original,"public"));opened.Add(b);
                var source=new Offer("S",1,charge-200,charge+Hour,1,100,1,5,90,110,4,10,1,24,5,from-1);
                Touch(env,charge-200);b.Event(charge-200,"REQUEST_OPEN","held","S",1,3,reason:"NATIVE_CONDITIONAL_SELECTION");
                Touch(env,charge-199);var q=env.Quote("S",charge-199)!;
                b.Event(charge-199,"OPEN_FILL","held","S",1,3,q.Ask,NativeFundedLedger.Fee(q,3,1),q.MarginPerUnit);
                b.held["held"]=new(source,charge-199,30m,3m,charge-200,charge-199);
                Touch(env,charge-3);b.Event(charge-3,"REQUEST_OPEN","pending","T",1,1,reason:"NATIVE_CONDITIONAL_SELECTION");
                b.pending["pending"]=new("pending",source with{Symbol="T",At=charge-3},charge-3,1,false,"NATIVE_CONDITIONAL_SELECTION");
                // No source observation was retained at the earlier charge clock.
                Touch(env,charge+1);b.Clock(charge+1);
                Check(!b.CurrentFundingKnown&&b.ledger.FundingChargeSnapshot().Length==1&&b.unknownFunding==1,
                    "ACTUAL_CONSUMER_REGISTERS_UNIQUE_CHARGE");
                Touch(env,charge+2);b.Tick(charge+2);
                Check(b.ledger.PositionSnapshot().Length==0&&b.pending.Count==0&&!b.FundingAllowsOpen&&
                    b.deferredFundingCycles.Count==1&&b.ownCycles.Count==0,"CLOSED_DEBT_PENDING_REFUSAL_AND_FEEDBACK_DEFERRED");
                b.FinalizeNative(charge+2);
                Write(Path.Combine(original,"market-continuation.json"),new MarketResume("MXM_ANNUAL_MONETARY_MARKET_PREFIX_V1",true,from,
                    charge+3,charge+2,env.Gap,env.Points.Select(x=>new MarketPoint(x.Key,x.Value[0].At,x.Value[0].Value,x.Value[1].At,x.Value[1].Value)).ToArray()));
                using var process=System.Diagnostics.Process.GetCurrentProcess();
                Write(Path.Combine(original,"process.json"),new[]{(long)Environment.ProcessId,process.StartTime.ToUniversalTime().Ticks});
                Write(output,new{Schema="MXM_FUNDING_CONSUMER_PROCESS_SEED_V1",Passed=true,SyntheticEvidence=true,
                    ChargeDebts=1,DeferredCycles=1,PendingIntents=0,SourceProcess=Environment.ProcessId,
                    SourceProcessStartTicks=process.StartTime.ToUniversalTime().Ticks});
                Console.WriteLine("CONSUMER_SEED_PERSISTED_EXITING_BEFORE_NEW_PROCESS_RESTORE");
                return;
                }
                var priorProcess=Read<long[]>(Path.Combine(original,"process.json"));
                using var processNow=System.Diagnostics.Process.GetCurrentProcess();
                Check(priorProcess[0]!=Environment.ProcessId||priorProcess[1]!=processNow.StartTime.ToUniversalTime().Ticks,
                    "CONSUMER_RESTORE_MUST_RUN_IN_A_DISTINCT_PROCESS");
                string resumed=Path.Combine(root,"restored"),resume=Path.Combine(resumed,"resume");Directory.CreateDirectory(resume);
                foreach(var file in Directory.GetFiles(Path.Combine(original,"protected")))File.Copy(file,Path.Combine(resume,Path.GetFileName(file)));
                File.Copy(Path.Combine(original,"market-continuation.json"),Path.Combine(resume,"market-continuation.json"));
                var restoredEnv=Setup(resumed,charge+3);
                var restored=new Book("JOINT_CYCLE_MANAGEMENT",restoredEnv,resumed,Path.Combine(resumed,"public"));opened.Add(restored);
                Check(restored.unknownFunding==1&&!restored.FundingAllowsOpen&&restored.deferredFundingCycles.Count==1,
                    "NEW_BOOK_INSTANCE_RECONSTRUCTS_DEBT_HISTORY_AND_DEFERRED_FEEDBACK");
                var recovery=new FundingRecoverySource("S",charge,charge+10,new string('e',64),100m,charge-10,true,
                    new[]{new NativeOriginalFxHop("EURUSD","EUR","USD",charge-10,1.10m,1.11m,true)});
                bool future=false;try{restoredEnv.AcceptFundingRecovery(recovery with{AvailableAt=charge+11},charge+10);}
                catch(InvalidDataException){future=true;}
                Check(future,"CONSUMER_REJECTS_FUTURE_RECOVERY_AVAILABILITY");
                restoredEnv.AcceptFundingRecovery(recovery,charge+10);
                Touch(restoredEnv,charge+10);decimal before=restored.ledger.Summary().CashEur;
                restored.Clock(charge+10);var after=restored.ledger.Summary();
                Check(restored.ledger.FundingChargeSnapshot().Single().SignedDeltaEur==-2.73m&&after.CashEur-before==-2.73m&&
                    restored.CurrentFundingKnown&&restored.FundingAllowsOpen&&restored.unknownFunding==1,
                    "HISTORICAL_WITNESS_DOES_NOT_BLOCK_RECONCILED_CURRENT_FUNDING");
                Check(restored.RiskPeak(after) is null&&after.HistoryEvidenceIncomplete,
                    "FUNDING_RECOVERY_ALONE_CANNOT_CERTIFY_OR_RESET_HISTORICAL_RISK");
                Check(restored.deferredFundingCycles.Count==0&&restored.ownCycles.Count==1&&
                    restored.ownCycles[0].SignedFinancingEur==-2.73m&&restored.ownCycles[0].AvailableAt==charge+10&&
                    restored.ownCycles[0].ClosedAt==charge+2,"RECOVERED_COMPLETE_FEEDBACK_MATURES_ONLY_AFTER_AUTHORITY");
                decimal cash=after.CashEur;Touch(restoredEnv,charge+11);restored.Clock(charge+11);
                Check(restored.ledger.Summary().CashEur==cash&&restored.ownCycles.Count==1&&restored.unknownFunding==1,
                    "CONSUMER_RECONCILIATION_AND_FEEDBACK_EXACTLY_ONCE");
                restored.MonthlyRestore(charge+11);
                Write(output,new{Schema="MXM_FUNDING_ACTUAL_CONSUMER_PROOF_V1",Passed=true,SyntheticEvidence=true,
                    NonzeroSignedChargeEur=-2.73m,CurrentFundingAuthorityRestored=true,HistoricalUnknownWitnessesRetained=1,
                    DistinctContractualCharges=1,PendingOpeningFillRefused=true,PostCloseSettlement=true,
                    DeferredFeedbackRestoredAndMatured=true,FeedbackAvailableAt=charge+10,PositionClosedAt=charge+2,
                    SeparateBookInstanceRestored=true,FreshProcessRestored=true,SourceProcess=priorProcess[0],RestoreProcess=Environment.ProcessId,
                    PreviousProcessMemoryAvailable=false,CheckpointRequired=true,OfficialHistoryOnlyReconstructionCertified=false,
                    HistoricalRiskAuthorityRestored=false,CapitalReset=false,PeakReset=false,
                    HistoricalBrokerAuthorityCertified=false,ProductStatelessCertified=false,Orders=0,CloudActivated=false});
                Console.WriteLine("ACTUAL_CONSUMER_UNIQUE_CHARGE_POST_CLOSE_NEW_BOOK_RECOVERY_AND_MATURE_FEEDBACK_PASS");
            }
            finally
            {
                foreach(var b in opened){b.money.Dispose();b.management.Dispose();b.admissions.Dispose();b.facts.Dispose();}
                if(phase=="restore")Directory.Delete(root,true);
            }
        }
    }
}
