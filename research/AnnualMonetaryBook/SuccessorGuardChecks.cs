using Mxm.Core;
internal static partial class Program
{
    sealed partial class Book
    {
    public static void VerifyAsOfFundingAndProtectivePreemption()
    {
        string root=Path.Combine(Path.GetTempPath(),"mxm-successor-guards-"+Guid.NewGuid().ToString("N"));
        const long from=86400000L,charge=5*86400000L,until=10*86400000L;
        var opened=new List<Book>();
        EnvironmentData Setup(string lane,long pointAt,bool robust=true,int swapType=0,bool directional=false)
        {
            string folder=Path.Combine(root,lane);Directory.CreateDirectory(folder);
            string[] symbols={"S","EURUSD"};
            Write(Path.Combine(folder,"manifest.json"),new Manifest(Study,from,until,101*Day,new string('a',64),new string('b',64),
                "h1.json",new string('c',64),symbols,Policy:robust?"DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1":null,DirectionalHeldAuthority:directional));
            Write(Path.Combine(folder,"terms.json"),symbols.Select(symbol=>
            {
                var c=new NativeObservedContractTerms(symbol,"USD",100*Day,1,1,100,1,4,0,1,0,"USD",0,
                    swapType,swapType==1?-365m:-1m,2m,2,24,0,3,false,0);
                return new Captured(symbol,from,100*Day,new Terms(c,new[]{new Margin(1,1,1)},true,0,false,0,2,2,new string('d',64),"FIXTURE"));
            }).ToArray());
            Write(Path.Combine(folder,"frozen.json"),Array.Empty<Frozen>());
            Write(Path.Combine(folder,"h1.json"),new Input(Array.Empty<NativeSourceSeries>()));
            Write(Path.Combine(folder,"coverage.json"),symbols.SelectMany(symbol=>new[]{"BID","ASK"}.Select(side=>
                new Coverage(symbol,side,from,new[]{new[]{from,until-1}}))).ToArray());
            var env=new EnvironmentData(folder);
            foreach(string symbol in symbols)
            {
                env.Points[symbol][0].At=env.Points[symbol][1].At=pointAt;
                env.Points[symbol][0].Value=symbol=="EURUSD"?1.10m:100m;
                env.Points[symbol][1].Value=symbol=="EURUSD"?1.11m:100.01m;
            }
            return env;
        }
        try
        {
            var known=Setup("known",charge-10);known.ObserveFundingAt(charge);
            Check(known.FundingEvidenceAt("S",charge,charge-1) is null&&
                known.FundingEvidenceAt("S",charge,charge) is {AvailableAt:var available}&&available==charge,
                "RAW_FIXING_OBSERVER_CANNOT_LEAK_AFTER_RESTORED_PREFIX");
            decimal? first=known.AccruedFinanceAsOf("S",4*Day+10,charge+100,1,1,4*Day+10);
            Check(first is <0m,"ELIGIBLE_EARLIER_TICK_AT_CHARGE_MUST_ACCRUE_NONZERO");
            known.VerifyFundingFixingRestore();
            Check(known.AccruedFinanceAsOf("S",4*Day+10,charge+100,1,1,4*Day+10)==first,"ASOF_CHARGE_FIXING_RESTORE_EXACT");
            var future=Setup("future",charge+1);future.ObserveFundingAt(charge);
            Check(future.AccruedFinanceAsOf("S",4*Day+10,charge+100,1,1,4*Day+10) is null,"FUTURE_TICK_CANNOT_SETTLE_EARLIER_CHARGE");
            var stale=Setup("stale",charge-30001);stale.ObserveFundingAt(charge);
            Check(stale.AccruedFinanceAsOf("S",4*Day+10,charge+100,1,1,4*Day+10) is null,"STALE_TICK_CANNOT_SETTLE_CHARGE");
            // The previous independent diagnostic knew how to separate BID
            // from ASK; now the actual financing consumer uses that authority.
            // Test a percentage tariff (BID required), not a points tariff.
            foreach(bool robust in new[]{false,true})
            {
                decimal? Charge(EnvironmentData e)
                {
                    if(robust)e.ObserveFundingAt(charge);
                    return e.AccruedFinanceAtClock("S",4*Day+10,charge,1,1,4*Day+10);
                }
                var full=Setup("percentage-full-"+robust,charge-10,robust,1);
                decimal? baseline=Charge(full);
                Check(baseline is <0m,"PERCENTAGE_CHARGE_REQUIRES_ACTUAL_BID");
                var bidOnly=Setup("percentage-bid-only-"+robust,charge-10,robust,1);
                bidOnly.Points["S"][1].At=charge-30001;
                Check(bidOnly.Direct("S",charge) is null&&bidOnly.Quote("S",charge) is null,
                    "FIXING_AUTHORITY_MUST_NOT_AUTHORIZE_EXECUTION");
                Check(Charge(bidOnly)==baseline,"FRESH_COVERED_BID_SETTLES_PERCENTAGE_WITH_STALE_ASK");
                var staleBid=Setup("percentage-stale-bid-"+robust,charge-10,robust,1);
                staleBid.Points["S"][0].At=charge-30001;
                Check(Charge(staleBid) is null,"STALE_BID_REMAINS_UNKNOWN");
                var futureBid=Setup("percentage-future-bid-"+robust,charge-10,robust,1);
                futureBid.Points["S"][0].At=charge+1;
                Check(Charge(futureBid) is null,"FUTURE_BID_REMAINS_UNKNOWN");
                var gapBid=Setup("percentage-uncovered-bid-"+robust,charge-10,robust,1);
                gapBid.Cover[("S","BID")]=new[]{new[]{from,charge-1}};
                Check(Charge(gapBid) is null,"UNCOVERED_BID_REMAINS_UNKNOWN");
                var crossed=Setup("percentage-crossed-"+robust,charge-10,robust,1);
                crossed.Points["S"][1].Value=99m;
                Check(Charge(crossed) is null,"CROSSED_OBSERVED_PAIR_REMAINS_UNKNOWN");
                var missingFx=Setup("percentage-fx-"+robust,charge-10,robust,1);
                missingFx.Points["EURUSD"][0].At=missingFx.Points["EURUSD"][1].At=charge-30001;
                Check(Charge(missingFx) is null,"VALID_BID_CANNOT_SUBSTITUTE_FOR_MISSING_FX");
            }
            foreach(bool robust in new[]{false,true})
            foreach(bool rateKnown in new[]{false,true})
            {
                string lane="no-mark-"+robust+"-"+rateKnown;long entryAt=charge-Hour;
                var source=Setup(lane,entryAt,robust);
                string path=Path.Combine(root,lane);
                var funded=new Book(robust?"ROBUST_GRAPH_MANAGEMENT":"ENTRY_AND_PROTECTION",source,path,path);opened.Add(funded);
                var proposal=new Offer("S",1,entryAt,charge+Hour,1,100,1,5,99,105,4,1,1,24,5,from);
                funded.Event(entryAt,"REQUEST_OPEN","funded","S",1,2,reason:"NATIVE_CONDITIONAL_SELECTION");
                var entryQuote=source.Quote("S",entryAt+1)!;
                funded.Event(entryAt+1,"OPEN_FILL","funded","S",1,2,entryQuote.Ask,NativeFundedLedger.Fee(entryQuote,2,1),entryQuote.MarginPerUnit);
                funded.held["funded"]=new(proposal,entryAt+1);
                source.Points["EURUSD"][0].At=source.Points["EURUSD"][1].At=rateKnown?charge-10:entryAt;
                source.InvalidateQuoteCaches();
                Check(source.Quote("S",charge) is null,"MISSING_INSTRUMENT_MARK_CONTROL");
                funded.Clock(charge);
                if(rateKnown)
                    Check(funded.ledger.Summary().CashEur<300&&funded.held["funded"].FundingLast==charge&&
                        funded.fundingGaps.Count==0,"KNOWN_CHARGE_MUST_POST_WITHOUT_UNNECESSARY_INSTRUMENT_MARK");
                else
                    Check(!funded.FundingAllowsOpen&&funded.fundingGaps.Count>0&&funded.held["funded"].FundingLast<charge,
                        "UNKNOWN_CHARGE_WITHOUT_MARK_MUST_BLOCK_PENDING_FILL_AND_NOT_ADVANCE");
            }
            foreach(bool robust in new[]{false,true})
            foreach(string cause in new[]{"UNRESOLVED_MONETARY_AUTHORITY","CURRENT_MONETARY_SOURCE_UNKNOWN",
                "REMAINING_DISTRIBUTION_OR_FINANCING_UNAVAILABLE","FORECAST_AUTHORITY_ENDED_WITHOUT_SUCCESSOR",
                "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION"})
            {
                string lane="priority-"+robust+"-"+cause;
                var source=Setup(lane,charge-100,robust);string path=Path.Combine(root,lane);
                var guarded=new Book(robust?"ROBUST_GRAPH_MANAGEMENT":"ECONOMIC_MANAGEMENT",source,path,path);opened.Add(guarded);
                var proposal=new Offer("S",1,charge-100,charge+Hour,1,100,1,5,99,105,4,1,1,24,5,from);
                guarded.Event(charge-100,"REQUEST_OPEN","priority","S",1,2,reason:"NATIVE_CONDITIONAL_SELECTION");
                var current=source.Quote("S",charge-99)!;
                guarded.Event(charge-99,"OPEN_FILL","priority","S",1,2,current.Ask,NativeFundedLedger.Fee(current,2,1),current.MarginPerUnit);
                guarded.held["priority"]=new(proposal,charge-99);
                var position=guarded.ledger.PositionSnapshot().Single();
                guarded.Close(charge-98,position,1,"ALTERNATIVE_CAPITAL_PRODUCTIVITY");
                decimal cashBefore=guarded.ledger.Summary().CashEur,riskBefore=guarded.ReservedRisk();
                if(cause=="UNRESOLVED_MONETARY_AUTHORITY")
                {
                    source.Points["EURUSD"][0].At=source.Points["EURUSD"][1].At=charge-30001;
                    source.InvalidateQuoteCaches();guarded.Clock(charge);
                    Check(!guarded.FundingAllowsOpen,"FUNDING_LOSS_CASE_MUST_BE_AUTHENTIC_CONSUMER_BRANCH");
                }
                else if(cause=="CURRENT_MONETARY_SOURCE_UNKNOWN")
                {
                    source.Points["S"][0].At=charge-30001;
                    source.InvalidateQuoteCaches();guarded.Tick(charge);
                }
                else guarded.Close(charge,position,position.Units,cause);
                Check(guarded.pending["priority"].Units==2&&guarded.pending["priority"].Close&&
                    guarded.ledger.PendingSnapshot().Single().Units==2&&guarded.ledger.PositionSnapshot().Single()==position&&
                    guarded.ledger.Summary().CashEur==cashBefore&&guarded.ReservedRisk()==riskBefore,
                    "FULL_PROTECTION_PREEMPTS_PARTIAL_WITHOUT_RELEASE_"+cause);
                guarded.MonthlyRestore(charge);
                Check(guarded.pending["priority"].Units==2&&guarded.ledger.PendingSnapshot().Single().Units==2,
                    "PROTECTION_PRIORITY_SURVIVES_LEDGER_AND_STRATEGY_RESTORE");
                guarded.Close(charge,position,1,"ALTERNATIVE_CAPITAL_PRODUCTIVITY");
                Check(guarded.pending["priority"].Units==2,"ECONOMIC_INTENT_CANNOT_DOWNGRADE_PENDING_PROTECTION");
                foreach(string symbol in new[]{"S","EURUSD"})
                    source.Points[symbol][0].At=source.Points[symbol][1].At=charge+2;
                source.InvalidateQuoteCaches();guarded.Tick(charge+2);
                Check(guarded.ledger.PositionSnapshot().Length==0&&guarded.pending.Count==0&&
                    guarded.ledger.ClosedFragments().Single().CompletesRoundTrip&&guarded.partialFills==0,
                    "LATER_ELIGIBLE_FILL_MUST_CLOSE_FULL_EXPOSURE_AFTER_RESTORE");
                if(cause=="UNRESOLVED_MONETARY_AUTHORITY")
                    Check(!guarded.FundingAllowsOpen&&guarded.fundingGaps.Count>0,
                        "FULL_CLOSE_CANNOT_ERASE_UNSETTLED_FINANCING");
            }
            foreach(int side in new[]{1,-1})
            {
                // Both directions use the actual closing side. The opposite
                // quote remains independently fresh for the accounting kernel.
                string lane="directional-close-"+side;
                long start=charge-100;
                var source=Setup(lane,start,directional:true);
                string path=Path.Combine(root,lane);
                var book=new Book("ROBUST_GRAPH_MANAGEMENT",source,path,path);opened.Add(book);
                var proposal=new Offer("S",1,start,charge+Hour,side,100,1,5,side==1?99:101,side==1?105:95,4,1,1,24,5,from);
                book.Event(start,"REQUEST_OPEN","side","S",side,2,reason:"NATIVE_CONDITIONAL_SELECTION");
                var quote=source.Quote("S",start+1)!;
                book.Event(start+1,"OPEN_FILL","side","S",side,2,side==1?quote.Ask:quote.Bid,
                    NativeFundedLedger.Fee(quote,2,side),quote.MarginPerUnit);
                book.held["side"]=new(proposal,start+1);
                var position=book.ledger.PositionSnapshot().Single();
                book.Close(start+2,position,position.Units,"ECONOMIC_CONTINUATION");
                int required=side==1?0:1;
                var otherOnly=Setup("directional-opposite-"+side,start,directional:true);
                otherOnly.Points["S"][1-required].At=start+3;otherOnly.InvalidateQuoteCaches();
                Check(otherOnly.Quote("S",start+3) is not null&&!otherOnly.LaterForClose("S",start+2,start+3,side),
                    "NEW_OPPOSITE_SIDE_ALONE_CANNOT_SETTLE_CLOSE");
                // Independent causal fixture: the opposite side has not
                // changed since entry, but the actual closing side has.
                source.Points["S"][required].At=start+4;source.InvalidateQuoteCaches();
                Check(!source.Later("S",start+2)&&source.LaterForClose("S",start+2,start+4,side)&&source.Quote("S",start+4) is not null,
                    "REQUIRED_SIDE_LATER_WITH_FRESH_OPPOSITE_ACCOUNTING_REFERENCE");
                book.Tick(start+4);
                Check(book.ledger.PositionSnapshot().Length==0&&book.pending.Count==0&&book.ledger.ClosedFragments().Single().CompletesRoundTrip,
                    "ACTUAL_CLOSE_CONSUMER_ACCEPTS_NEW_TRADE_SIDE_WITH_FULL_ASOF_QUOTE");
                var gap=Setup("directional-gap-"+side,charge-10,directional:true);
                gap.Points["S"][1-required].At=charge-30001;gap.InvalidateQuoteCaches();
                Check(gap.HeldTradeSideAt("S",charge,side).HasValue&&gap.Quote("S",charge) is null&&
                    !gap.HeldTradeSideAt("S",charge,-side).HasValue,
                    "HELD_TRADE_SIDE_NOT_A_FULL_MARK_OR_OPPOSITE_AUTHORITY");
                gap.Points["S"][required].At=charge-30001;
                Check(!gap.HeldTradeSideAt("S",charge,side).HasValue,"STALE_REQUIRED_SIDE_REFUSED");
            }
            // Actual consumer: both LONG and SHORT fresh trade-side stops
            // preempt an untransmitted economic reduction without a fill.
            foreach(int stopSide in new[]{1,-1})
            {
            string stopLane="directional-stop-"+stopSide;
            var stopEnv=Setup(stopLane,charge-100,directional:true);
            string stopPath=Path.Combine(root,stopLane);
            var stopBook=new Book("ROBUST_GRAPH_MANAGEMENT",stopEnv,stopPath,stopPath);opened.Add(stopBook);
            var stopOffer=new Offer("S",1,charge-100,charge+Hour,stopSide,100,1,5,
                stopSide==1?99:101,stopSide==1?105:95,4,1,1,24,5,from);
            stopBook.Event(charge-100,"REQUEST_OPEN","stop","S",stopSide,2,reason:"NATIVE_CONDITIONAL_SELECTION");
            var stopQuote=stopEnv.Quote("S",charge-99)!;
            stopBook.Event(charge-99,"OPEN_FILL","stop","S",stopSide,2,stopSide==1?stopQuote.Ask:stopQuote.Bid,
                NativeFundedLedger.Fee(stopQuote,2,stopSide),stopQuote.MarginPerUnit);
            stopBook.held["stop"]=new(stopOffer,charge-99);
            stopBook.Close(charge-98,stopBook.ledger.PositionSnapshot().Single(),1,"ALTERNATIVE_CAPITAL_PRODUCTIVITY");
            int stopRequired=stopSide==1?0:1;
            stopEnv.Points["S"][stopRequired].At=charge;stopEnv.Points["S"][stopRequired].Value=stopSide==1?98m:102m;
            stopEnv.Points["S"][1-stopRequired].At=charge-30001;stopEnv.InvalidateQuoteCaches();
            stopBook.Tick(charge);
            Check(stopBook.pending["stop"].Units==2&&stopBook.pending["stop"].Reason==NativeUnifiedPortfolioEngine.NativeStopModelReason&&
                stopBook.ledger.PositionSnapshot().Single().Units==2&&stopBook.ledger.Summary().LiquidationEquityEur is null,
                "SINGLE_TRADE_SIDE_STOP_PREEMPTS_PARTIAL_WITHOUT_FILL_OR_EQUITY_"+stopSide);
            }
            Console.WriteLine("DIRECTIONAL_LONG_SHORT_ACTUAL_STOP_PREEMPTION_PASS");
            var env=Setup("preempt",charge-100);
            string folder=Path.Combine(root,"preempt");var b=new Book("ROBUST_GRAPH_MANAGEMENT",env,folder,folder);opened.Add(b);
            var offer=new Offer("S",1,charge-100,charge+Hour,1,100,1,5,99,105,4,1,1,24,5,from);
            b.Event(charge-100,"REQUEST_OPEN","p","S",1,2,reason:"NATIVE_CONDITIONAL_SELECTION");
            var q=env.Quote("S",charge-99)!;
            b.Event(charge-99,"OPEN_FILL","p","S",1,2,q.Ask,NativeFundedLedger.Fee(q,2,1),q.MarginPerUnit);
            b.held["p"]=new(offer,charge-99);
            var p=b.ledger.PositionSnapshot().Single();
            b.Close(charge-98,p,1,"ALTERNATIVE_CAPITAL_PRODUCTIVITY");
            Check(b.pending["p"].Units==1,"LEGAL_PARTIAL_ECONOMIC_INTENT_SEEDED");
            b.TryProtectiveSupersession(charge-97,p,"OBSERVED_TRADE_SIDE_STOP_TRIGGER");
            Check(b.pending["p"].Units==2&&b.pending["p"].Reason==NativeUnifiedPortfolioEngine.NativeStopModelReason&&
                b.ledger.PositionSnapshot().Single().Units==2,"NATIVE_STOP_PREEMPTS_PARTIAL_WITHOUT_RELEASING_HELD_CAPITAL");
            b.FinalizeEconomicClock();
            Check(b.ledger.Summary().CashEur==300-NativeFundedLedger.Fee(q,2,1),"PENDING_PROTECTIVE_REPLACEMENT_DOES_NOT_BOOK_LIQUIDATION");
            Console.WriteLine("ASOF_NONZERO_FUNDING_FUTURE_STALE_RESTORE_AND_ALL_PROTECTIVE_PARTIAL_PREEMPTIONS_PASS");
        }
        finally
        {
            foreach(var b in opened){b.money.Dispose();b.management.Dispose();b.admissions.Dispose();b.facts.Dispose();}
            if(Directory.Exists(root))Directory.Delete(root,true);
        }
    }
    }
}
