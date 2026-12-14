using Mxm.Core;
internal static class NativeReusableValuationChecks
{
    public static void Run(Action<bool,string> check)
    {
        var w=new NativeHistoricalFundingPrefix("AUTHENTIC_LATEST_PREFIX",100,300,200,1.2m,true,true);
        var r=new NativeValuationPrefix("EURUSD","BID",w,new string('a',64));
        var registry=new NativeReusableValuationRegistry(new[]{r});
        check(registry.At("EURUSD",true,199) is null,"registry never borrows a future observation");
        check(registry.At("EURUSD",true,301) is null,"registry never extends proven coverage");
        check(registry.At("EURUSD",true,250)?.PriceAtCharge(250,1000)==1.2m,"registry rebinds only inside proven prefix");
        check(registry.At("EURUSD",false,250) is null,"registry quote sides stay independent");
        var conflict=new NativeReusableValuationRegistry(new[]{r,r with {Witness=w with {Price=1.3m}}});
        check(conflict.At("EURUSD",true,250) is null,"conflicting authentic prefixes remain missing");
        // Compare the allocation-free lookup to the original descending,
        // collect-all semantics, including ties, gaps, and conflicting overlaps.
        var random=new Random(271126);
        var rows=Enumerable.Range(0,256).Select(i=>
        {
            long observed=100+random.Next(0,100);
            var witness=w with {At=observed,SearchFrom=observed-random.Next(0,20),
                SearchThrough=observed+random.Next(0,100),Price=1m+random.Next(0,3)/10m};
            return r with {Symbol=i%3==0?"GBPUSD":"EURUSD",Side=i%2==0?"ASK":"BID",Witness=witness};
        }).Concat(new[]{r,r}).ToArray();
        var indexed=new NativeReusableValuationRegistry(rows);
        var compact=new NativeReusableValuationRegistry(rows,compact:true);
        using var stream=new System.IO.MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(rows));
        var streamed=NativeReusableValuationRegistry.FromArrayStream(stream,new System.Text.Json.JsonSerializerOptions());
        bool parity=true;
        foreach(string symbol in new[]{"EURUSD","GBPUSD","ABSENT"})
        foreach(bool bid in new[]{false,true})
        for(long at=75;at<=320;at++)
        {
            var usable=rows.Where(x=>x.Symbol==symbol&&x.Side==(bid?"BID":"ASK"))
                .OrderBy(x=>x.Witness.At).Reverse()
                .Where(x=>x.Witness.At<=at&&x.Witness.SearchFrom<=at&&at<=x.Witness.SearchThrough)
                .Select(x=>x.Witness).ToArray();
            var expected=usable.Length==0||usable.Any(x=>x.At!=usable[0].At||x.Price!=usable[0].Price)
                ?null:usable[0] with {SearchThrough=at};
            parity&=indexed.At(symbol,bid,at)==expected&&compact.At(symbol,bid,at)==expected&&streamed.At(symbol,bid,at)==expected;
        }
        check(parity,"allocation-free registry equals original overlap semantics at every deterministic clock");
        check(!NativeUnifiedPortfolioEngine.WitnessedPortfolioProtectionDue(null,.31m)&&
            !NativeUnifiedPortfolioEngine.WitnessedPortfolioProtectionDue(220m,.2799m)&&
            NativeUnifiedPortfolioEngine.WitnessedPortfolioProtectionDue(215m,.28m)&&
            NativeUnifiedPortfolioEngine.WitnessedPortfolioProtectionDue(0m,.30m),
            "witnessed risk guard retains the 28 percent preventive threshold and rejects unknown equity");
        check(NativePendingCapitalGate.PreventiveDrawdownReserveFits(230m,300m,14m)&&
            !NativePendingCapitalGate.PreventiveDrawdownReserveFits(230m,300m,14.01m)&&
            !NativePendingCapitalGate.PreventiveDrawdownReserveFits(null,300m,0m),
            "preventive aggregate reserve rejects unknown equity");
        check(NativeSimulatedCloseLifecycle.CloseIntentExpired("MODEL_UNTRANSMITTED_OLD",600001,600000)&&
            !NativeSimulatedCloseLifecycle.CloseIntentExpired(NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason,86400000,600000),
            "only opt-in protective requests persist across gaps");
        var ledger=new NativeFundedLedger();var before=ledger.Checkpoint();
        var summary=ledger.InspectConditionalValuation(1000,Array.Empty<LedgerQuote>());
        check(summary.CashEur==300m&&summary.LiquidationEquityEur==300m&&ledger.Checkpoint()==before,
            "conditional valuation preserves original cash events and checkpoint");
        var book=new NativeFundedLedger(0L);
        LedgerQuote Q(long clock,decimal bid=100m)=>new("A",clock,bid,bid+1m,1m,1m,0m,0m,1m);
        LedgerEvent E(string kind,long clock,decimal execution=0m)=>new(kind,clock,kind,"P","A",1,1m,
            execution,0m,1m,0m,clock-1,clock-2,1L,"SYNTHETIC_FROZEN_TEST",new string('b',64),new[]{Q(clock)});
        book.Apply(E("REQUEST_OPEN",1000));book.Apply(E("OPEN_FILL",1001,101m));
        var heldCheckpoint=book.Checkpoint();
        check(book.Summary(5000).LiquidationEquityEur is null,"frozen held book retains its missing original mark");
        var staleMargin=book.InspectModeledHeldMargin(5000);
        check(staleMargin.RecordedEntryMarginFloorEur==1m&&staleMargin.CurrentModeledMarginEur is null&&
            !staleMargin.CurrentBrokerMarginCertified&&!staleMargin.FreeMarginCertified&&
            book.Summary(5000).FreeMarginEur is null&&book.Checkpoint()==heldCheckpoint,
            "known modeled entry margin lower bound never masquerades as current or free margin");
        var freshMargin=book.InspectModeledHeldMargin(1001);
        check(freshMargin.RecordedEntryMarginFloorEur==1m&&freshMargin.CurrentModeledMarginEur==1m,
            "fresh modeled margin is calculated independently");
        var measured=book.InspectConditionalValuation(5000,new[]{Q(5000,102m) with {MarginPerUnit=2m}});
        check(measured.LiquidationEquityEur==301m&&measured.UsedMarginEur==2m&&measured.FreeMarginEur==299m,
            "new authentic-shaped held marks recover liquidation equity and margin without a new fill");
        check(book.Checkpoint()==heldCheckpoint&&book.Summary().CashEur==300m,
            "held restatement leaves the original event chain position and cash byte-identical");
        foreach(var bad in new[]{Q(5000,102m) with {ExitFeePerUnit=-1m},
            Q(5000,102m) with {SellFeePerUnit=-1m},Q(5000,102m) with {ExitFeeFloor=-1m},
            Q(5000,102m) with {MarginPerUnit=0m},Q(5000,102m) with {LiquidationSlippagePerSide=-1m}})
        {
            bool totalRejected=false,positionRejected=false;
            try{book.InspectConditionalValuation(5000,new[]{bad});}
            catch(ArgumentException ex){totalRejected=ex.Message=="VALUATION_MARK_CONTRACT";}
            try{book.InspectConditionalPositions(5000,new[]{bad});}
            catch(ArgumentException ex){positionRejected=ex.Message=="VALUATION_MARK_CONTRACT";}
            check(totalRejected&&positionRejected&&book.Checkpoint()==heldCheckpoint,
                "conditional portfolio and position values share ledger quote authority without mutating saved state");
        }
        // Valid outer checkpoint hash does not create monetary authority for a
        // corrupt inner mark. Test the actual restore consumer.
        var wire=System.Text.Json.Nodes.JsonNode.Parse(heldCheckpoint)!;
        var payload=System.Text.Json.Nodes.JsonNode.Parse(wire["Payload"]!.GetValue<string>())!;
        payload["Quotes"]!["A"]!["ExitFeeFloor"]=-1m;
        string badPayload=payload.ToJsonString();
        wire["Payload"]=badPayload;
        wire["Sha256"]=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(badPayload))).ToLowerInvariant();
        bool restoreRejected=false;
        try{NativeFundedLedger.Restore(wire.ToJsonString());}
        catch(ArgumentException ex){restoreRejected=ex.Message=="NATIVE_LEDGER_CHECKPOINT_QUOTE_AUTHORITY";}
        check(restoreRejected,"checkpoint checksum cannot authorize invalid monetary quote");
        var position=book.InspectConditionalPositions(5000,new[]{Q(5000,102m)}).Single();
        check(position.PositionId=="P"&&position.FloatingAfterExitCostsEur==1m&&position.MarginEur==1m&&
            book.Checkpoint()==heldCheckpoint,"individual conditional value uses native exit economics without changing the book");
        check(book.InspectConditionalPositions(5000,Array.Empty<LedgerQuote>()).Single().FloatingAfterExitCostsEur is null,
            "missing held evidence remains unknown in individual monetary valuation");
        string hash=new string('b',64);
        var contract=new NativeObservedContractTerms("A","EUR",1000,1m,1m,10m,1m,1,0,1,0,"EUR",0,
            null,null,null,null,null,null,null,null,null);
        var scenario=new NativeResearchMonetaryScenario(hash,hash,1000,1000,100000,contract);
        var prefix=new NativeValuationPrefix("A","BID",
            new NativeHistoricalFundingPrefix("AUTHENTIC_LATEST_PREFIX",1001,5000,4999,102m,true,true),hash);
        var sideInput=new NativeSingleSideValuationInput("P",book.Summary().EventChainHash,5000,scenario,new[]{prefix},
            Array.Empty<NativeOriginalFxHop>(),null,null);
        var sideMoney=book.InspectSeparateMonetaryValuation(5000,new[]{sideInput});
        check(sideMoney is {BookedCashPlusFloatingEur:301m,Held:1,Pending:0}&&
            sideMoney.Positions.Single().FloatingAfterExitCostsEur==1m&&
            sideMoney.Positions.Single().ObservedAt==4999&&!sideMoney.AdmissionAuthorityCertified&&
            !sideMoney.FreeCapitalCertified&&!sideMoney.ExecutionCertified&&!sideMoney.ContinuousDrawdownCertified&&
            sideMoney.ValuationScope=="ALTERNATIVE_DECLARED_TARIFF_NOT_ORIGINAL_RESTATEMENT"&&
            sideMoney.DeclaredScenarioIdentity is {Length:64}&&!sideMoney.OriginalBookTariffIdentityCertified&&
            !sideMoney.CompleteHistoricalFundingCertified&&
            book.Summary(5000).LiquidationEquityEur is null&&book.Checkpoint()==heldCheckpoint,
            "native ledger consumes a fresh trade side without creating quote margin or admission authority");
        // Known recorded charges alone never certify all historical windows.
        check(sideMoney.FundingChargeAuthorityKnown&&!sideMoney.CompleteHistoricalFundingCertified,
            "absence of recorded charge debt is not complete historical funding proof");
        var wrongSide=sideInput with{TradeSideEvidence=new[]{prefix with{Side="ASK"}}};
        check(book.InspectSeparateMonetaryValuation(5000,new[]{wrongSide}).BookedCashPlusFloatingEur is null,
            "opposite side never supplies missing trade-side money");
        var conflictSide=sideInput with{TradeSideEvidence=new[]{prefix,prefix with{Witness=prefix.Witness with{Price=103m}}}};
        check(book.InspectSeparateMonetaryValuation(5000,new[]{conflictSide}).BookedCashPlusFloatingEur is null,
            "contradictory authentic-shaped prefixes remain unknown");
        var stale=sideInput with{At=40000,TradeSideEvidence=new[]{prefix with{Witness=prefix.Witness with{SearchThrough=40000}}}};
        check(book.InspectSeparateMonetaryValuation(40000,new[]{stale}).BookedCashPlusFloatingEur is null,
            "one-sided monetary consumption never relaxes 30000ms freshness");
        bool bound=false;
        try{book.InspectSeparateMonetaryValuation(5000,new[]{sideInput with{BookEventChainHash=new string('c',64)}});}
        catch(ArgumentException ex){bound=ex.Message=="SINGLE_SIDE_BOOK_IDENTITY";}
        check(bound,"trade-side witness cannot be rebound to a different ledger state");
        book.Apply(new LedgerEvent("due",1002,NativeFundedLedger.FundingChargeDueKind,"P","A",1,1m,
            0m,0m,0m,0m,1002,1002,0,"CONTRACT_CHARGE_OPERANDS_UNKNOWN",hash,new[]{Q(1002)})
            {FundingChargeAt=1002,FundingTermsSha256=hash});
        var debtState=book.Checkpoint();
        var restated=book.InspectConditionalValuation(5000,new[]{Q(5000,102m)});
        check(restated.LiquidationEquityEur is null&&restated.FreeMarginEur is null&&restated.UsedMarginEur==1m,
            "full quote restatement cannot overwrite a known unresolved funding charge");
        var debtMoney=book.InspectSeparateMonetaryValuation(5000,new[]{sideInput with{BookEventChainHash=book.Summary().EventChainHash}});
        check(debtMoney.BookedCashPlusFloatingEur==301m&&!debtMoney.FundingChargeAuthorityKnown&&
            !debtMoney.AdmissionAuthorityCertified&&!debtMoney.CompleteHistoricalFundingCertified&&
            book.Checkpoint()==debtState&&book.Summary(5000).LiquidationEquityEur is null,
            "known floating and booked cash remain distinct from unreconciled funding and equity");
    }
}
