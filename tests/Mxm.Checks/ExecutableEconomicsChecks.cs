using System;
using Mxm.Core;

internal static class ExecutableEconomicsChecks
{
    public static void Run(Action<bool,string> check)
    {
        var opening = new LedgerQuote("FX", 2_000, 100m, 102m, .80m, .90m, .10m, .20m, 15m);
        foreach(var plan in new[] { (Side: 1, Stop: 97m, Target: 108m), (Side: -1, Stop: 105m, Target: 94m) })
        foreach(decimal slip in new[]{.50m, 1m})
        {
            var bracket = NativeExecutableEconomics.Bracket(opening, plan.Side, 1m, plan.Stop, plan.Target, slip, slip);
            decimal target = Settle(opening, plan.Side, plan.Target, slip, slip);
            decimal stop = Settle(opening, plan.Side, plan.Stop, slip, slip);
            check(bracket.RewardEur == target && bracket.RiskEur == -stop,
                "Executable-side estimate reconciles exactly to modeled stop and target fills for both sides");
            check(bracket.RewardEur == (slip==.50m ? 3.60m : 2.80m) &&
                  bracket.RiskEur == (slip==.50m ? 5.80m : 6.70m),
                "Spread is applied once and adverse slippage is explicit and direction-aware");
            decimal delayed = plan.Stop-plan.Side*2m;
            decimal observed = Settle(opening, plan.Side, delayed, slip, slip+.15m);
            check(observed == NativeExecutableEconomics.EstimateNet(opening, ExitQuote(opening, plan.Side, delayed),
                plan.Side, 1m, bracket.Entry, delayed, slip+.15m) && observed < stop,
                "The ledger settles beyond the stop using a strictly later observed price");
        }

        decimal atom=.0000000000000000000000000001m;
        decimal[] ledgerOrder={10m,atom,-10m};
        decimal[] groupedOrder={10m,-10m,atom};
        check(ledgerOrder.Sum()!=groupedOrder.Sum()&&
            NativeExactMonetarySum.Sum(ledgerOrder)==NativeExactMonetarySum.Sum(groupedOrder)&&
            NativeExactMonetarySum.Sum(ledgerOrder)=="0.0000000000000000000000000001",
            "Exact monetary atoms remain invariant when decimal addition changes under regrouping");
        IndependentCashFixtures(check);
        IndependentTransactionOperands(check);
        UnknownProjectionFixtures(check);
        var boundary=new LedgerQuote("A",2000,1m,1m,1m,1m,0m,0m,0m){LiquidationSlippagePerSide=1m};
        check(NativeExecutableEconomics.ExecutableExitPriceOrUnknown(1m,1,1m) is null&&
            NativeExecutableEconomics.ExecutableExitPriceOrUnknown(1m,1,2m) is null&&
            NativeExecutableEconomics.ExecutableExitPriceOrUnknown(1m,1,.999m)==.001m&&
            NativeExecutableEconomics.LiquidationIncrementalOrUnknown(boundary,1,1m,100m) is null&&
            NativeExecutableEconomics.LiquidationIncrementalOrUnknown(boundary,-1,1m,100m)==98m,
            "shared output authority distinguishes zero negative adjacent positive and side-specific outcomes");
        bool invalidOperand=false;
        try{NativeExecutableEconomics.LiquidationIncrementalOrUnknown(boundary,1,-1m,100m);}
        catch(ArgumentException e){invalidOperand=e.Message=="LIQUIDATION_INCREMENTAL_IDENTITY";}
        check(invalidOperand,"nullable output never hides invalid monetary input");
        ExecutableFxProjectionFixtures(check);
    }


    static void UnknownProjectionFixtures(Action<bool,string> check)
    {
        var q=new LedgerQuote("A",2000,10m,10m,1m,1m,0m,0m,0m);
        check(NativeExecutableEconomics.LiquidationIncrementalOrUnknown(
            q with {LiquidationSlippagePerSide=2m},1,1m,10m)==-2m&&
            NativeExecutableEconomics.BracketOrUnknown(q,1,1m,1m,20m,0m,2m) is null,
            "positive current liquidation8 cannot authorize impossible prospective stop-minus-slippage -1");
        check(NativeExecutableEconomics.EstimateNetOrUnknown(q,q,1,1m,10m,1m,2m) is null&&
            NativeExecutableEconomics.EstimateNetOrUnknown(q,q,1,1m,10m,20m,20m) is null&&
            NativeExecutableEconomics.BracketOrUnknown(q,-1,1m,20m,1m,10m,0m) is null,
            "unsupported stop target and short entry preserve unknown rather than inventing money");
        foreach(int side in new[]{1,-1})
        {
            var valid=NativeExecutableEconomics.BracketOrUnknown(q,side,1m,10m-side*3m,10m+side*5m,0m,0m);
            check(valid==new NativeExecutableBracket(10m,3m,5m)&&
                NativeExecutableEconomics.EstimateNetOrUnknown(q,q,side,1m,10m,10m,1m)==-1m,
                "nullable projections preserve exact valid geometry negative NET zero fees and absent margin");
        }
        foreach(Action invalid in new Action[]{
            ()=>NativeExecutableEconomics.EstimateNetOrUnknown(q,q with {Symbol="B"},1,1m,10m,1m,2m),
            ()=>NativeExecutableEconomics.BracketOrUnknown(q,1,0m,1m,20m,0m,2m),
            ()=>NativeExecutableEconomics.BracketOrUnknown(q,1,1m,1m,-20m,0m,2m)})
        {
            bool refused=false;try{invalid();}catch(ArgumentException){refused=true;}
            check(refused,"unsupported output never masks invalid quote identity volume or other leg");
        }
    }

    static void IndependentTransactionOperands(Action<bool,string> check)
    {
        // Independent auditor counterexample and symmetric controls. Margin is
        // intentionally unknown; this calculation has no admission authority.
        var q=new LedgerQuote("A",2000,100m,100m,1m,1m,0m,0m,0m);
        bool Reject(Action operation)
        {
            try{operation();return false;}catch(ArgumentException){return true;}
        }
        foreach(int side in new[]{1,-1})
        {
            check(Reject(()=>NativeExecutableEconomics.EstimateNet(q,q,side,1m,100m,100m,-1m)),
                "negative independent exit slippage cannot manufacture stationary NET");
            check(NativeExecutableEconomics.EstimateNet(q,q,side,1m,100m,100m,0m)==0m&&
                NativeExecutableEconomics.EstimateNet(q,q,side,1m,100m,100m,1m)==-1m,
                "zero costs and legitimate negative NET are retained without margin authority");
            check(NativeExecutableEconomics.EstimateNet(q,q,side,1m,100m,100m+side*5m,0m)==5m&&
                NativeExecutableEconomics.Bracket(q,side,1m,100m-side*3m,100m+side*5m,0m,0m)
                    ==new NativeExecutableBracket(100m,3m,5m),
                "prospective levels remain independent of current quote price");
            check(Reject(()=>NativeExecutableEconomics.EntryPrice(q,side,-1m))&&
                Reject(()=>NativeExecutableEconomics.ExitPrice(100m,side,-1m))&&
                Reject(()=>NativeExecutableEconomics.Bracket(q,side,1m,97m,105m,-1m,0m)),
                "independent negative slippage refused by price and bracket consumers");
            check(Reject(()=>NativeExecutableEconomics.EstimateNet(q,q with {Symbol="B"},side,1m,100m,100m,0m))&&
                Reject(()=>NativeExecutableEconomics.EstimateNet(q,q,side,0m,100m,100m,0m))&&
                Reject(()=>NativeExecutableEconomics.EstimateNet(q,q,side,-1m,100m,100m,0m))&&
                Reject(()=>NativeExecutableEconomics.EstimateNet(q,q,side,1m,0m,100m,0m))&&
                Reject(()=>NativeExecutableEconomics.EstimateNet(q,q,side,1m,100m,0m,0m)),
                "money requires symbol identity, positive volume and independent positive prices");
            check(Reject(()=>NativeExecutableEconomics.ClosedPriceMoney(q,q,side,1m,100m,100m+side,0m,0m))&&
                Reject(()=>NativeExecutableEconomics.ClosedPriceMoney(q,q,side,1m,100m,100m+side,0m,-1m)),
                "quote-bound settlement refuses unbound price and negative slippage");
            var settled=NativeExecutableEconomics.ClosedPriceMoney(q,q,side,1m,100m,100m-side,0m,1m);
            check(settled.Gross==0m&&settled.Spread==0m&&settled.Slippage==1m&&settled.Converted==-1m,
                "settlement decomposition retains adverse execution in both orientations");
        }
        foreach(int bad in new[]{0,2,-2})
            check(Reject(()=>NativeExecutableEconomics.EntryPrice(q,bad,0m))&&
                Reject(()=>NativeExecutableEconomics.ExitPrice(100m,bad,0m))&&
                Reject(()=>NativeExecutableEconomics.EstimateNet(q,q,bad,1m,100m,100m,0m)),
                "invalid trade orientation is not a monetary multiplier");
        check(Reject(()=>NativeExecutableEconomics.EstimateNet(q,q,1,1m,100m,1m,1m))&&
            Reject(()=>NativeExecutableEconomics.LiquidationIncremental(q with {LiquidationSlippagePerSide=100m},1,1m,100m)),
            "nonpositive computed exit is not an executable monetary price");
    }

    static void ExecutableFxProjectionFixtures(Action<bool,string> check)
    {
        var q=new LedgerQuote("FX",2000,100m,102m,.80m,.90m,.10m,.20m,15m);
        foreach(int side in new[]{1,-1})
        {
            var p=NativeExecutableFxProjection.FromQuote(q,side,1m,.50m,.50m);
            check(p.PriceDragQuote==3m&&p.SeparateFeesEur==.40m&&p.StationaryDebitEur==3.10m,
                "Independent FX projection components");
            check(p.ExecutableNet(5m,0m)==1.20m&&p.LegacyNet(5m,0m)==.90m,
                "Independent positive quote movement converted only after friction");
            check(p.ExecutableNet(1m,0m)==-2.20m&&p.LegacyNet(1m,0m)==-2.30m,
                "Independent sign crossing after price friction");
            check(p.ExecutableNet(-2m,.2m)==-5.10m&&p.LegacyNet(-2m,.2m)==-5.10m,
                "Adverse movement and funding ceiling kept distinct");
            foreach(decimal credit in new[]{.1m,.8m,1m,2m})
            foreach(decimal premium in new[]{0m,.01m,.1m})
            foreach(decimal units in new[]{.1m,1m,100m})
            foreach(decimal movement in new[]{-10m,0m,.1m,1m,3m,10m})
            {
                var z=NativeExecutableFxProjection.FromQuote(q with {EurCredit=credit,EurDebit=credit+premium},side,units,.5m,.5m);
                decimal x=movement*units;
                decimal expected=premium*Math.Min(Math.Max(x,0m),3m*units);
                decimal difference=z.ExecutableNet(x,.23m)-z.LegacyNet(x,.23m);
                check(Math.Abs(difference-expected)<.000000001m&&
                    Math.Abs(z.AnalyticDifference(x)-expected)<.000000001m&&difference>=0m,
                    "Signed FX domain invariant on volume, movement, credit/debit and both sides");
            }
        }
        var a=new NativeEconomicOfferIdentity(2000,"FX",1,1m,97m,108m,"H1x1",100m,102m,.8m,.9m,3m,.4m,0m);
        check(a==(a with {})&&a!=(a with {Target=109m})&&a!=(a with {Side=-1})&&
            a!=(a with {FundingCeiling=.1m})&&a!=(a with {Resolution="H1x4"}),
            "Economic offer identity distinguishes executable terms, not family labels");
    }

    // Independent hand-derived EUR cash witnesses. These constants do not call
    // EntryPrice, ExitPrice, Fee, ConvertQuote or ClosedPriceMoney for expectations.
    // Fixtures certify arithmetic only: no market observation or fill is claimed.
    static void IndependentCashFixtures(Action<bool,string> check)
    {
        const string hash="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var entry=new LedgerQuote("FX",2000,100m,102m,.80m,.90m,.10m,.20m,15m)
            with { SellFeePerUnit=.15m };
        LedgerEvent Fact(string id,long at,string kind,int side,decimal units,
            decimal price=0m,decimal fee=0m,LedgerQuote[]? marks=null,decimal financing=0m)
            =>new(id,at,kind,"cash-fixture","FX",side,units,price,fee,15m,.50m,
                at-1,at-1,100L,"SYNTHETIC_INDEPENDENT_CASH_WITNESS",hash,
                marks??Array.Empty<LedgerQuote>(),financing);

        // Stationary quotes: pay the 2-unit spread and two adverse half-unit
        // slips once, convert a six-quote-unit debit at .90, pay .50 in fees.
        foreach(int side in new[]{1,-1})
        foreach(decimal signedFunding in new[]{.40m,-.40m})
        {
            var book=new NativeFundedLedger();
            book.Apply(Fact("open-request",1000,"REQUEST_OPEN",side,2m));
            book.Apply(Fact("open",2000,"OPEN_FILL",side,2m,
                side==1?102.50m:99.50m,side==1?.20m:.30m,new[]{entry}));
            check(book.Summary().LiquidationEquityEur==294.10m,
                "Independent stationary long/short liquidation equity: EUR294.10");
            var unavailable=book.Summary(3001);
            check(unavailable.LiquidationEquityEur is null && unavailable.UsedMarginEur is null,
                "Independent cash witness: stale held quote does not invent equity");
            book.Apply(Fact("funding",2500,"FINANCING",side,2m,financing:signedFunding));
            book.Apply(Fact("close-request",3000,"REQUEST_CLOSE",side,2m));
            book.Apply(Fact("close",4000,"CLOSE_FILL",side,2m,
                side==1?99.50m:102.50m,side==1?.30m:.20m,new[]{entry with {At=4000}}));
            decimal expected=signedFunding>0m?-5.50m:-6.30m;
            var fragment=book.ClosedFragments()[0];
            check(fragment.GrossEur==0m && fragment.NetEur==expected &&
                fragment.CommissionsEur==.50m && fragment.FinancingEur==-signedFunding &&
                book.Summary().CashEur==300m+expected &&
                book.Summary().CompleteRoundTrips==1,
                "Independent stationary cash witness: both orientations and funding signs");
        }

        // Two-unit long, then 1-unit exits at 107.50 and 98.50.
        // Quote cash differences: +5 and -4; EUR credit 4, debit 3.60.
        // Entry fee .20, exit floors .20 each, financing credit .40.
        // Final net: 4 - 3.60 - .60 + .40 = .20.
        var partialBook=new NativeFundedLedger();
        partialBook.Apply(Fact("p-request",1000,"REQUEST_OPEN",1,2m));
        partialBook.Apply(Fact("p-open",2000,"OPEN_FILL",1,2m,102.50m,.20m,new[]{entry}));
        partialBook.Apply(Fact("p-finance",2500,"FINANCING",1,2m,financing:.40m));
        partialBook.Apply(Fact("p-close-request",3000,"REQUEST_CLOSE",1,2m));
        var up=entry with {At=4000,Bid=108m,Ask=110m};
        var part=Fact("p-part",4000,"CLOSE_FILL",1,1m,107.50m,.20m,new[]{up});
        var before=partialBook.Summary();
        bool mismatchRejected=false;
        try { partialBook.Apply(part with {EventId="wrong-side",Side=-1}); }
        catch(ArgumentException) { mismatchRejected=true; }
        check(mismatchRejected && before==partialBook.Summary(),
            "Independent event contract: mismatched held orientation cannot settle or change state");
        partialBook.Apply(part);
        var middle=partialBook.Summary();
        var first=partialBook.ClosedFragments()[0];
        check(first.NetEur==3.90m && first.GrossEur==6.80m &&
            first.SpreadEur==1.70m && first.SlippageEur==.85m &&
            first.ConversionEur==.25m && first.CommissionsEur==.30m &&
            first.FinancingEur==-.20m && middle.CashEur==304m &&
            middle.LiquidationEquityEur==307.80m && middle.UsedMarginEur==15m &&
            middle.CompleteRoundTrips==0,
            "Independent partial close: signed FX, apportioned entry fee and funding, incremental exit floor");
        partialBook.Apply(part);
        check(middle==partialBook.Summary(),"Independent partial close: duplicate has no monetary effect");
        var down=entry with {At=5000,Bid=99m,Ask=101m};
        partialBook.Apply(Fact("p-final",5000,"CLOSE_FILL",1,1m,98.50m,.20m,new[]{down}));
        var last=partialBook.ClosedFragments()[1];
        var end=partialBook.Summary();
        check(last.NetEur==-3.70m && last.GrossEur==-.85m &&
            last.SpreadEur==1.70m && last.SlippageEur==.85m &&
            last.ConversionEur==.20m && last.CommissionsEur==.30m &&
            last.FinancingEur==-.20m && end.CashEur==300.20m &&
            end.LiquidationEquityEur==300.20m && end.UsedMarginEur==0m &&
            end.ClosedNetEur==.20m && end.CompleteRoundTrips==1 &&
            end.OpenPositions==0 && end.PendingIntents==0,
            "Independent complete cash witness: no double fee, financing, spread or premature round trip");
        check(Math.Abs(end.ObservedPeakEur-307.80m)<.000000001m &&
            Math.Abs(end.MaximumSampledDrawdown-(7.60m/307.80m))<.000000001m,
            "Independent peak witness after partial close");
        var direct=NativeBrokerContractCosts.ComposeCausalQuoteToEur("USD",2000,
            new[]{new NativeOriginalFxHop("USDEUR","USD","EUR",2000,.80m,.90m,true)});
        var reverse=NativeBrokerContractCosts.ComposeCausalQuoteToEur("USD",2000,
            new[]{new NativeOriginalFxHop("EURUSD","EUR","USD",2000,1.25m,2m,true)});
        check(direct.CreditToEur==.80m && direct.DebitToEur==.90m &&
            reverse.CreditToEur==.50m && reverse.DebitToEur==.80m,
            "Independent FX route: sale at bid and purchase at ask, reciprocal sides");
    }

    static LedgerQuote ExitQuote(LedgerQuote entry, int side, decimal level)
        => entry with { At=4_000, Bid=side>0?level:level-2m, Ask=side>0?level+2m:level };

    static decimal Settle(LedgerQuote entry, int side, decimal exitSide, decimal entrySlip, decimal exitSlip)
    {
        var ledger = new NativeFundedLedger();
        var exit = ExitQuote(entry, side, exitSide);
        LedgerEvent Fact(string kind, long at, LedgerQuote[] quotes, decimal price=0m, decimal fee=0m)
            => new(kind, at, kind, "position", entry.Symbol, side, 1m, price, fee, 15m, entrySlip,
                at, at-1, 100L, "SYNTHETIC_ARITHMETIC_ONLY", new string('a',64),quotes);
        ledger.Apply(Fact("REQUEST_OPEN", 1_000, Array.Empty<LedgerQuote>()));
        ledger.Apply(Fact("OPEN_FILL", 2_000, new[]{entry}, side>0?entry.Ask+entrySlip:entry.Bid-entrySlip, .20m));
        ledger.Apply(Fact("REQUEST_CLOSE", 3_000, Array.Empty<LedgerQuote>()));
        ledger.Apply(Fact("CLOSE_FILL", 4_000, new[]{exit}, exitSide-side*exitSlip, .20m)
            with { ObservedExitSlippagePerSide=exitSlip });
        var fragment = ledger.ClosedFragments()[0];
        if(Math.Abs(fragment.GrossEur-fragment.SpreadEur!.Value-fragment.SlippageEur!.Value-
            fragment.ConversionEur!.Value-fragment.CommissionsEur-fragment.NetEur)>.000000000001m)
            throw new InvalidOperationException("EXECUTABLE_ARITHMETIC_COST_WATERFALL");
        return fragment.NetEur;
    }
}
