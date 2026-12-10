using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record HeldRecoveryReceipt(string Symbol,long At,string Status,long? BidAt=null,long? AskAt=null,
        string? EvidenceIdentity=null,LedgerQuote? Quote=null);

    sealed partial class EerProtectionTape
    {
        public object ValuationSideEvidence(string symbol,bool bid,long at)=>Side(symbol,bid).ValuationSideEvidence(at);
    }

    sealed partial class EerEvidence
    {
        // Exact/latest covered prefix for held valuation only. Never creates
        // a market frame or a new tick; the original observation times remain
        // evidence. No market-time or wall-time extrapolation across missing
        // coverage, no unrelated registry. Closed-session recovery requires
        // both exact prefixes and the existing conditional official calendar.
        public bool RecoverClosedCoveredHeldMarks {get;init;}
        public string? RecoveryRegistryIdentity {get;init;}
        SourceQuote? RecoveryPair(string symbol,long at,out string status)
        {
            status="TAPE_MISSING";
            if(ValuationTape is null)return null;
            var pair=ComposedHeldPair(symbol,at,out bool conflict);
            if(conflict){status="CONFLICTING_FRESH_SIDES";return null;}
            if(pair is not null){status="AUTHENTIC_COMPOSED_FRESH_SIDES";return pair;}
            pair=CoveredStablePair(symbol,at,out conflict,allowBoth:true);
            if(conflict){status="CONFLICTING_COVERED_SIDES";return null;}
            if(pair is not null){status="AUTHENTIC_LATEST_COVERED_PAIR_NO_EXECUTION";return pair;}
            if(!RecoverClosedCoveredHeldMarks){status="NO_COMPLETE_SUPPORTED_PAIR";return null;}
            if(marketTimeCalendars.GetValueOrDefault(symbol)?.Valid!=true)
            {status="CONDITIONAL_CALENDAR_MISSING_OR_INVALID";return null;}
            if(!VerifiedClosedNow(symbol,at))
            {status="OPEN_OR_AMBIGUOUS_CLOCK_NO_COMPLETE_SUPPORTED_PAIR";return null;}
            pair=ClosedCoveredPair(symbol,at,out conflict);
            status=conflict?"CONFLICTING_CLOSED_PREFIX":pair is null?"CLOSED_PREFIX_COVERAGE_OR_REOPEN_UNSUPPORTED":
                "CONDITIONAL_OFFICIAL_CLOSED_COVERED_PAIR_NO_EXECUTION";
            return conflict?null:pair;
        }
        NativeOriginalFxRate? RecoveryFx(string asset,long at,List<object> witnesses,out string reason)
        {
            reason="FX_ROUTE_MISSING/"+asset;
            if(asset=="EUR"){reason="SUPPORTED";return new(1m,1m,Array.Empty<string>());}
            if(!Input.Routes.TryGetValue(asset,out var route)||route.Length is <1 or >4)return null;
            decimal credit=1m,debit=1m;string current=asset;
            var visited=new HashSet<string>(StringComparer.Ordinal){asset};
            foreach(var hop in route)
            {
                var q=RecoveryPair(hop.Symbol,at,out string basis);
                if(q is null){reason="FX/"+asset+"/"+hop.Symbol+"/"+basis;return null;}
                if(hop.BaseAsset==hop.QuoteAsset||q.Bid<=0m||q.Ask<q.Bid||
                    q.BidAt>at||q.AskAt>at){reason="FX_INCONSISTENT_HOP";return null;}
                if(hop.BaseAsset==current){credit*=q.Bid;debit*=q.Ask;current=hop.QuoteAsset;}
                else if(hop.QuoteAsset==current){credit/=q.Ask;debit/=q.Bid;current=hop.BaseAsset;}
                else{reason="FX_ROUTE_DISCONNECTED";return null;}
                if(!visited.Add(current)){reason="FX_ROUTE_CYCLE";return null;}
                witnesses.Add(new{Asset=asset,hop.Symbol,hop.BaseAsset,hop.QuoteAsset,q.BidAt,q.AskAt,Basis=basis,q.Bid,q.Ask});
            }
            if(current!="EUR"||credit<=0m||debit<credit){reason="FX_ROUTE_INCONSISTENT";return null;}
            reason="SUPPORTED";return new(credit,debit,route.Select(h=>h.Symbol).ToArray());
        }
        public HeldRecoveryReceipt RecoverJointHeldMark(EerMarket market,long at,int cost)
        {
            string name=market.Market.Name;
            HeldRecoveryReceipt Missing(string reason)=>new(name,at,reason);
            if(market.Market.DatedDevelopment is not {} terms||!terms.Contract.OriginalBrokerAuthenticated||
                terms.Contract.ObservedAtUtcMs>at)return Missing("DATED_AUTHENTIC_TERMS_UNSUPPORTED");
            if(cost is not (0 or 2))return Missing("UNREGISTERED_COST");
            var q=RecoveryPair(name,at,out string basis);
            if(q is null)return Missing(basis);
            var c=terms.Contract;
            if(c.MinimumUnits<=0m||q.BidAt>at||q.AskAt>at||q.Bid<=0m||q.Ask<q.Bid)
                return Missing("INCONSISTENT_PAIR_OR_VOLUME");
            var witnesses=new List<object>();
            try
            {
                var fx=RecoveryFx(c.QuoteAsset,at,witnesses,out string fxReason);
                if(fx is null)return Missing(fxReason);
                // Match the exact SCurrent fee calculation; optional routes
                // remain optional only when QuoteBothDirections permits it.
                var usd=RecoveryFx("USD",at,witnesses,out _);
                var min=c.MinimumCommissionAsset is {} a?RecoveryFx(a,at,witnesses,out _):null;
                decimal margin=terms.Margin.Where(x=>x.Units>0m).Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max()*c.MinimumUnits;
                if(margin<=0m)return Missing("MARGIN_EVIDENCE_MISSING");
                decimal stress=cost/2m;
                var mark=NativeBrokerContractCosts.QuoteBothDirections(c,new(at,q.Bid,q.Ask,
                    fx.CreditToEur,fx.DebitToEur,usd?.DebitToEur??0m,min?.DebitToEur,
                    margin,c.MinimumUnits,(q.Ask-q.Bid)*stress)).Quote;
                mark=mark with{LiquidationSlippagePerSide=(mark.Ask-mark.Bid)*stress,
                    ExitFeePerUnit=mark.ExitFeePerUnit*(1m+stress),ExitFeeFloor=mark.ExitFeeFloor*(1m+stress),
                    SellFeePerUnit=mark.SellFeePerUnit*(1m+stress)};
                string identity=NativeActionTargets.Hash(new{Input.EvidenceManifestSha256,terms.Digest,name,at,cost,
                    Basis=basis,q.BidAt,q.AskAt,Mark=mark,FxWitnesses=witnesses,RecoveryRegistryIdentity});
                return new(name,at,basis,q.BidAt,q.AskAt,identity,mark);
            }
            catch(ArgumentException){return Missing("CONTRACT_FEE_ROUTE_UNSUPPORTED");}
            catch(OverflowException){return Missing("MONETARY_OVERFLOW");}
        }
    }

    sealed record V3GapTarget(string Source,string Symbol,long At,long PriorClock,long ProtectiveFillAt,int Count=1,int[]? Costs=null);
    sealed record V3GapRegistration(string Study,long OriginalRun,long OriginalArtifact,string OriginalZipSha256,V3GapTarget[] Targets);
    public static int RunV3HeldGapReadback(string manifestPath,string registrationPath,string output)
    {
        var manifest=JsonSerializer.Deserialize<V3Manifest>(File.ReadAllBytes(manifestPath),Json)!;
        var registration=JsonSerializer.Deserialize<V3GapRegistration>(File.ReadAllBytes(registrationPath),Json)!;
        bool residual=registration.Study=="OWNER_V3_HELD_RESIDUAL_REPAIR_1";
        if(manifest.Study!=V3CoherentStudy||
            (residual?registration.OriginalArtifact!=16363238813||registration.Targets.Length!=3||
                registration.Targets.Sum(t=>t.Count)!=34||registration.Targets.Sum(t=>t.Count*(t.Costs?.Length??0))!=45:
                registration.Study!="OWNER_V3_HELD_MARK_REPAIR_1"||registration.OriginalArtifact!=16305211778||registration.Targets.Length!=2))
            throw new InvalidDataException("V3_HELD_GAP_SCOPE");
        var registry=V3RecoveryRegistry(manifest);
        var receipts=new List<object>();var authority=new List<object>();
        var affected=new HashSet<(string Source,int Cost)>();int recovered=0,appearances=0;
        var targets=registration.Targets.SelectMany(t=>Enumerable.Range(0,t.Count).Select(i=>t with {
            At=t.At+i*EurStep,PriorClock=i==0?t.PriorClock:t.At+(i-1)*EurStep,Count=1})).ToArray();
        if(targets.Select(t=>(t.Source,t.Symbol,t.At)).Distinct().Count()!=targets.Length||
            targets.Any(t=>t.PriorClock>=t.At||t.At>=t.ProtectiveFillAt))throw new InvalidDataException("V3_GAP_CLOCK_SCOPE");
        // Open and index each authentic source only once, not once per gap.
        foreach(var group in targets.GroupBy(t=>t.Source))
        {
            var spec=manifest.Sources.Single(x=>x.Label==group.Key);
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("V3_HELD_GAP_SOURCE");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            // Exact prior book is restored and digest-checked by the existing
            // preparation before this credential-free readback. A captured
            // mode is NOT a historical continuous mode sequence.
            if(residual)
            foreach(int cost in group.SelectMany(t=>t.Costs??Array.Empty<int>()).Distinct().OrderBy(x=>x))
            {
                string path=Path.Combine(Path.GetDirectoryName(manifestPath)!,"original-coherent","corrected",
                    spec.Label,$"book-V3_COHERENT_EXPERT-S{cost}.json");
                using var book=JsonDocument.Parse(File.ReadAllBytes(path));
                int open=0,close=0,unknown=0,closeOldFullGateBlocked=0,closeNewGateBlocked=0,openNewGateBlocked=0;
                foreach(var fill in book.RootElement.GetProperty("Fills").EnumerateArray())
                {
                    string kind=fill.GetProperty("Kind").GetString()!;
                    if(kind!="OPEN_FILL"&&kind!="CLOSE_FILL")continue;
                    bool exit=kind=="CLOSE_FILL";if(exit)close++;else open++;
                    string symbol=fill.GetProperty("Quote").GetProperty("Symbol").GetString()!;
                    long at=fill.GetProperty("At").GetInt64();int side=fill.GetProperty("Side").GetInt32();
                    var m=input.Markets.SingleOrDefault(x=>x.Market.Name==symbol);
                    if(m?.Market.DatedDevelopment is not {} t||t.Contract.ObservedAtUtcMs>at||
                        t.TradingMode is <0 or >3||m.Market.EnabledAtCapture is null||side is not (1 or -1))
                    {unknown++;continue;}
                    bool full=t.TradingMode==0&&m.Market.EnabledAtCapture==true;
                    if(exit)
                    {
                        if(!full)closeOldFullGateBlocked++;
                        if(!NativeDirectionalEligibility.AllowsHeldClose(t.TradingMode,m.Market.EnabledAtCapture,side))closeNewGateBlocked++;
                    }
                    else if(!NativeDirectionalEligibility.Allows(t.TradingMode,m.Market.EnabledAtCapture,t.ShortAllowed,side))
                        openNewGateBlocked++;
                }
                bool changed=closeOldFullGateBlocked>0||closeNewGateBlocked>0||openNewGateBlocked>0;
                if(changed)affected.Add((spec.Label,cost));
                authority.Add(new{Source=spec.Label,Cost=cost,OpenFills=open,CloseFills=close,UnknownModeOrClock=unknown,
                    OldFullGateBlockedCloses=closeOldFullGateBlocked,NewHeldGateBlockedCloses=closeNewGateBlocked,
                    NewOpenGateBlockedOpens=openNewGateBlocked,ConditionalPopulationAffected=changed,
                    ActualHistoricalModeContinuityCertified=false});
            }
            using var tape=new EerProtectionTape(spec.TickDirectory);
            var original=new EerEvidence(input);
            var previous=new EerEvidence(input){ValuationTape=tape};
            var recovery=new EerEvidence(input){ValuationTape=tape,RecoverClosedCoveredHeldMarks=residual,
                HeldRegistry=registry,RecoveryRegistryIdentity=manifest.RecoveryRegistrySha256};
            foreach(var target in group)
            {
            var market=input.Markets.Single(x=>x.Market.Name==target.Symbol);
            if(market.Market.DatedDevelopment is not {} terms)throw new InvalidDataException("V3_HELD_GAP_TERMS");
            var assets=new[]{terms.Contract.QuoteAsset,"USD",terms.Contract.MinimumCommissionAsset}
                .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            var symbols=assets.SelectMany(x=>input.Routes.GetValueOrDefault(x)??Array.Empty<EerHop>()).Select(x=>x.Symbol)
                .Append(target.Symbol).Distinct(StringComparer.Ordinal).ToArray();
            var clocks=residual?new[]{target.At}:new[]{target.PriorClock,target.At,target.ProtectiveFillAt};
            foreach(long at in clocks)
            {
                var q=SCurrent(original,tape,market,at,2,0,out string reason,valuationOnly:true);
                var candidate=recovery.RecoverJointHeldMark(market,at,2);
                // The targeted recovery must be valid at both cost settings.
                var zero=recovery.RecoverJointHeldMark(market,at,0);
                var prior=previous.RecoverJointHeldMark(market,at,2);
                bool support=q is null&&candidate.Quote is not null&&zero.Quote is not null&&
                    (!residual||prior.Quote is null);
                if(at==target.At&&support)
                {
                    recovered++;appearances+=target.Costs?.Length??2;
                    foreach(int cost in target.Costs??new[]{0,2})affected.Add((target.Source,cost));
                }
                receipts.Add(new{target.Source,target.Symbol,At=at,IsOriginalGap=at==target.At,
                    OriginalMarkSupported=q is not null,OriginalStatus=reason.StartsWith("CONTRACT_FEE_ROUTE/",StringComparison.Ordinal)?"CONTRACT_FEE_ROUTE":reason,
                    Costs=target.Costs??new[]{0,2},PreviousRecoveryStatus=prior.Status,RecoveryStatus=candidate.Status,RecoveredBothCostSettings=support,candidate.BidAt,candidate.AskAt,candidate.EvidenceIdentity,
                    OriginalFX=assets.Select(a=>new{Asset=a,Supported=original.ConversionAt(a,at,false,tape) is not null}).ToArray(),
                    SourceSides=symbols.Select(s=>new{Symbol=s,Bid=tape.ValuationSideEvidence(s,true,at),
                        Ask=tape.ValuationSideEvidence(s,false,at),RawPairAvailable=tape.QuoteAt(s,at) is not null,
                        GridPairAvailable=JFresh(original.At(s,at),at),ClosedCalendar=original.VerifiedClosedNow(s,at)}).ToArray(),
                    ExecutionPermission=false});
            }
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{registration.Study,registration.OriginalArtifact,
            OriginalZipSha256=registration.OriginalZipSha256,Targets=targets.Length,RecoveredOriginalGaps=recovered,
            BothOriginalGapsRecovered=recovered==targets.Length,RecoveredAffectedAppearances=appearances,Receipts=receipts,
            ActionAuthorityPopulation=authority,AffectedBooks=affected.OrderBy(x=>x.Source,StringComparer.Ordinal).ThenBy(x=>x.Cost)
                .Select(x=>new{x.Source,x.Cost}).ToArray(),
            SourceBrokerRequests=0,PolicyEvaluations=0,Orders=0,CloudActivated=false,ContinuousDrawdownCertified=false},Json));
        return 0;
    }
    sealed record V3RemainingDemand(string Symbol,long At,int Cost,string Position);
    public static int RunV3RemainingTrajectoryReadback(string manifestPath,string demandsPath,string output)
    {
        var manifest=JsonSerializer.Deserialize<V3Manifest>(File.ReadAllBytes(manifestPath),Json)!;
        var demands=JsonSerializer.Deserialize<V3RemainingDemand[]>(File.ReadAllBytes(demandsPath),Json)!;
        if(manifest.Study!=V3JointStudy||manifest.RecoveryRegistrySha256!="f592b3e0e884168abf7354e60c5bedbe5ae75b3030b9fecffd238baaca5e3245"||
            demands.Length!=24||demands.Count(x=>x.Cost==0)!=12||demands.Count(x=>x.Cost==2)!=12||
            demands.Select(x=>(x.Cost,x.At,x.Position)).Distinct().Count()!=24||
            demands.Any(x=>x.At<=0||string.IsNullOrWhiteSpace(x.Position)||string.IsNullOrWhiteSpace(x.Symbol)))
            throw new InvalidDataException("V3_REMAINING_TRAJECTORY_EXACT_SCOPE");
        var spec=manifest.Sources.Single(x=>x.Label=="CURRENT_EXPOSED");
        if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("V3_REMAINING_TRAJECTORY_SOURCE");
        var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
        using var tape=new EerProtectionTape(spec.TickDirectory);
        var original=new EerEvidence(input);
        var recovery=new EerEvidence(input){ValuationTape=tape,RecoverClosedCoveredHeldMarks=true,
            HeldRegistry=V3RecoveryRegistry(manifest),RecoveryRegistryIdentity=manifest.RecoveryRegistrySha256};
        var receipts=new List<object>();
        foreach(var d in demands.OrderBy(x=>x.At).ThenBy(x=>x.Cost))
        {
            var market=input.Markets.Single(x=>x.Market.Name==d.Symbol);
            if(market.Market.DatedDevelopment is not {} terms)throw new InvalidDataException("V3_REMAINING_TRAJECTORY_TERMS");
            var assets=new[]{terms.Contract.QuoteAsset,"USD",terms.Contract.MinimumCommissionAsset}
                .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            var symbols=assets.SelectMany(x=>input.Routes.GetValueOrDefault(x)??Array.Empty<EerHop>()).Select(x=>x.Symbol)
                .Append(d.Symbol).Distinct(StringComparer.Ordinal).ToArray();
            var q=SCurrent(original,tape,market,d.At,d.Cost,0,out string reason,valuationOnly:true);
            var r=recovery.RecoverJointHeldMark(market,d.At,d.Cost);
            receipts.Add(new{d.Symbol,d.At,d.Cost,d.Position,OriginalMarkSupported=q is not null,
                OriginalStatus=reason.StartsWith("CONTRACT_FEE_ROUTE/",StringComparison.Ordinal)?"CONTRACT_FEE_ROUTE":reason,
                RecoveryStatus=r.Status,RecoveredValuation=r.Quote is not null,r.EvidenceIdentity,r.BidAt,r.AskAt,
                SourceSides=symbols.Select(s=>new{Symbol=s,Bid=tape.ValuationSideEvidence(s,true,d.At),
                    Ask=tape.ValuationSideEvidence(s,false,d.At),RawPairAvailable=tape.QuoteAt(s,d.At) is not null,
                    ClosedCalendar=original.VerifiedClosedNow(s,d.At)}).ToArray(),ExecutionPermission=false});
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Source=spec.Label,SourceSha256=spec.SourceSha256,
            DemandsSha256=FactorialFileSha(demandsPath),RegistrySha256=manifest.RecoveryRegistrySha256,Receipts=receipts,
            Orders=0,PolicyEvaluations=0,SourceBrokerRequests=0,CloudActivated=false},Json));return 0;
    }

}
