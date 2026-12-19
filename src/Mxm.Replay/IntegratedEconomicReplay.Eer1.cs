using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record EerHop(string Symbol,string BaseAsset,string QuoteAsset);
    sealed record EerTape(string Name,SourceQuote[] Quotes,DatedRolloverQuote[] FundingQuotes);
    sealed record EerMarket(SourceMarket Market,long TermsAcquiredAt,long[]? ScheduledClocks)
    {
        public long[]? AmbiguousCalendarClocks { get; init; }
        public string? CalendarStatus { get; init; }
        public long[]? ClosedRolloverClocks { get; init; }
    }
    sealed record EerInput(long Start,long FitEnd,long End,string ProtocolSha256,string EngineRevision,
        string EvidenceManifestSha256,long SourceAcquiredAt,EerMarket[] Markets,EerTape[] Tapes,
        Dictionary<string,EerHop[]> Routes)
    {
        public bool ExtendedEconomicContext { get; init; }
    }
    sealed class EerStream
    {
        public EerMarket Source;
        public Dictionary<string,int> Counts=new(StringComparer.Ordinal);
        public Dictionary<long,string> Availability=new();
        public void Mark(long at,string reason){Count(reason);Availability[at]=reason;}
        public EerStream(EerMarket source){Source=source;}
        public void Count(string reason)=>Counts[reason]=Counts.GetValueOrDefault(reason)+1;
        public long? Next(long at)
        {
            if(Source.ScheduledClocks is not { } schedule)return null;
            int i=Array.BinarySearch(schedule,at);
            if(i<0)return null;
            if(i+1>=schedule.Length)return null;
            long next=schedule[i+1];
            if(Source.AmbiguousCalendarClocks is {Length:>0} ambiguous)
            {
                int first=Array.BinarySearch(ambiguous,at);
                if(first<0)first=~first;
                if(first<ambiguous.Length&&ambiguous[first]<next)return null;
            }
            return next;
        }

        public long? AtOrAfter(long from,long at)
        {
            if(Source.ScheduledClocks is not { } schedule)return null;
            int i=Array.BinarySearch(schedule,from);
            if(i<0)i=~i;
            if(i>=schedule.Length)return null;
            if(Source.AmbiguousCalendarClocks is {Length:>0} ambiguous)
            {
                int first=Array.BinarySearch(ambiguous,at);
                if(first<0)first=~first;
                if(first<ambiguous.Length&&ambiguous[first]<schedule[i])return null;
            }
            return schedule[i];
        }
    }
    static string EerHash(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    sealed partial class EerEvidence
    {
        public bool UseRecoveredEconomicFamilies { get; init; }
        readonly Dictionary<string,Dictionary<long,NativeRidgeEconomicForecast[]>> ridgeForecasts=new(StringComparer.Ordinal);
        NativeRidgeEconomicForecast[]? Ridge(SourceMarket market,long at)
        {
            if(market.RecoveryRidge is null)return null;
            if(!ridgeForecasts.TryGetValue(market.Name,out var rows))
                ridgeForecasts.Add(market.Name,rows=market.RecoveryRidge.GroupBy(x=>x.DecisionAt).ToDictionary(x=>x.Key,x=>x.ToArray()));
            return rows.GetValueOrDefault(at);
        }
        readonly Dictionary<string,NativeRecoveryHistory> recoveryHistories=new(StringComparer.Ordinal);
        NativeRecoveryForecast? Recovery(SourceMarket market,long at,NativeBarContext context)
        {
            if(!UseRecoveredEconomicFamilies)return null;
            if(!recoveryHistories.TryGetValue(market.Name,out var model))
                recoveryHistories.Add(market.Name,model=new(market.RecoveryH1??market.H1));
            return model.At(at,context.For(NativeBarTimeframe.H1).Bars);
        }
        public long MinimumFundingHorizonMs {get;init;}
        public bool CaptureHoldingValuationGaps {get;init;}
        public bool CaptureFamilyBarrierWindows {get;init;}
        public bool CaptureExtendedFamilyBarrierHistory {get;init;}
        public bool RecoverFreshHoldingMarks {get;init;}
        public bool RecoverFreshRegistryHoldingMarks {get;init;}
        public bool CaptureBetweenDecisionValuationGaps {get;init;}
        readonly HashSet<(string Symbol,long At,string Reason)> holdingValuationGaps=new();
        public sealed record HoldingGapCheckpoint(string Symbol,long At,string Reason);
        public HoldingGapCheckpoint[] SaveHoldingGaps()=>holdingValuationGaps.Select(x=>
            new HoldingGapCheckpoint(x.Symbol,x.At,x.Reason)).ToArray();
        public void RestoreHoldingGaps(HoldingGapCheckpoint[] saved,long lastClock)
        {
            if(holdingValuationGaps.Count!=0||saved.Any(x=>x.At>lastClock))
                throw new InvalidDataException("FACTORIAL_CHECKPOINT_HOLDING_GAPS");
            foreach(var row in saved)
                if(!holdingValuationGaps.Add((row.Symbol,row.At,row.Reason)))
                    throw new InvalidDataException("FACTORIAL_CHECKPOINT_DUPLICATE_GAP");
        }
        public object HoldingValuationGapReport()=>HoldingValuationGapReport(holdingValuationGaps);
        internal static object HoldingValuationGapReport(IEnumerable<(string Symbol,long At,string Reason)> gaps)=>gaps.GroupBy(x=>new{x.Symbol,x.Reason})
            .OrderBy(g=>g.Key.Symbol,StringComparer.Ordinal).ThenBy(g=>g.Key.Reason,StringComparer.Ordinal)
            .Select(g=>new{g.Key.Symbol,g.Key.Reason,Clocks=g.Select(x=>x.At).OrderBy(x=>x).ToArray()}).ToArray();
        // MAI-3 B5: the persisted gap Reason is the pre-PR-5 vocabulary, byte for
        // byte; downstream research keys on it (owner_common_valuation_recovery.py
        // startswith, owner_ordinal_readback_repair.py ==, reusable_valuation_evidence.py
        // tuple key). Lane provenance lives only in this separate additive report.
        internal static string HoldingGapReason(bool between,string reason)=>between?"BETWEEN_DECISIONS/"+reason:reason;
        public object HoldingValuationLaneProvenance()=>HoldingValuationLaneProvenance(ValuationTape,holdingValuationGaps,Input.Routes);
        internal static readonly string[] TapeRelatedGapReasons={"NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED",
            "MISSING_CLOSED_BID_WITNESS","MISSING_CLOSED_ASK_WITNESS","INCONSISTENT_CLOSED_MARK"};
        public const string NotTapeRelatedState="NOT_APPLICABLE_REASON_NOT_PROTECTION_TAPE";
        public const string NoValuationTapeState="NO_VALUATION_TAPE_BOUND";
        // MAI-4 B4: quote conversion reads the protection tape of the route
        // symbols (SourceConversionAt), so MISSING_QUOTE_CONVERSION:* is tape
        // related. Its route lanes are classified when the route is resolvable,
        // otherwise the honest state below is emitted; never NOT_APPLICABLE.
        public const string ConversionRouteNotClassifiedState="CONVERSION_ROUTE_LANES_NOT_CLASSIFIED";
        public const string QuoteConversionReasonPrefix="MISSING_QUOTE_CONVERSION:";
        public sealed record GapLaneProvenanceRow(string Symbol,long At,string Reason,string LaneProvenanceState,
            string BidState,string AskState,string BidCollectedLanes,string BidUncollectedLanes,string AskCollectedLanes,
            string AskUncollectedLanes,int BidSourceTicks,int AskSourceTicks);
        // B4: provenance is classified per gap clock from the bound tape (actual
        // ticks + coverage at that clock), computed lazily at report time so a
        // restored checkpoint yields the same rows. Clocks sharing an identical
        // classification are grouped only for size.
        internal static GapLaneProvenanceRow[] HoldingValuationLaneProvenanceRows(EerProtectionTape? tape,IEnumerable<(string Symbol,long At,string Reason)> gaps,
            IReadOnlyDictionary<string,EerHop[]>? routes=null)
            =>gaps.OrderBy(x=>x.Symbol,StringComparer.Ordinal).ThenBy(x=>x.At).ThenBy(x=>x.Reason,StringComparer.Ordinal).Select(g=>
            {
                string baseReason=g.Reason.StartsWith("BETWEEN_DECISIONS/",StringComparison.Ordinal)?g.Reason["BETWEEN_DECISIONS/".Length..]:g.Reason;
                if(baseReason.StartsWith(QuoteConversionReasonPrefix,StringComparison.Ordinal))
                {
                    string asset=baseReason[QuoteConversionReasonPrefix.Length..];
                    if(tape is null||routes is null||!routes.TryGetValue(asset,out var route)||route.Length is <1 or >4)
                        return new GapLaneProvenanceRow(g.Symbol,g.At,g.Reason,ConversionRouteNotClassifiedState,"","","","","","",0,0);
                    var hopStates=route.Select(h=>(h.Symbol,P:tape.ProvenanceAt(h.Symbol,g.At))).ToArray();
                    // Worst (most severe) route hop decides the combined state.
                    var worst=hopStates.OrderBy(x=>RouteSeverity(x.P.State)).First();
                    return new GapLaneProvenanceRow(g.Symbol,g.At,g.Reason,worst.P.State,worst.P.Bid.State,worst.P.Ask.State,
                        string.Join(",",hopStates.Select(x=>x.Symbol+":"+string.Join("|",x.P.Bid.CollectedLanes))),
                        string.Join(",",hopStates.Select(x=>x.Symbol+":"+string.Join("|",x.P.Bid.UncollectedLanes))),
                        string.Join(",",hopStates.Select(x=>x.Symbol+":"+string.Join("|",x.P.Ask.CollectedLanes))),
                        string.Join(",",hopStates.Select(x=>x.Symbol+":"+string.Join("|",x.P.Ask.UncollectedLanes))),
                        worst.P.Bid.SourceTicks,worst.P.Ask.SourceTicks);
                }
                if(!TapeRelatedGapReasons.Contains(baseReason))
                    return new GapLaneProvenanceRow(g.Symbol,g.At,g.Reason,NotTapeRelatedState,"","","","","","",0,0);
                if(tape is null)
                    return new GapLaneProvenanceRow(g.Symbol,g.At,g.Reason,NoValuationTapeState,"","","","","","",0,0);
                var p=tape.ProvenanceAt(g.Symbol,g.At);
                return new GapLaneProvenanceRow(g.Symbol,g.At,g.Reason,p.State,p.Bid.State,p.Ask.State,
                    string.Join(",",p.Bid.CollectedLanes),string.Join(",",p.Bid.UncollectedLanes),
                    string.Join(",",p.Ask.CollectedLanes),string.Join(",",p.Ask.UncollectedLanes),p.Bid.SourceTicks,p.Ask.SourceTicks);
            }).ToArray();
        static int RouteSeverity(string state)=>state switch
        {
            EerProtectionTape.UncollectedLaneState=>0,EerProtectionTape.EmptyLaneFileState=>1,EerProtectionTape.OutOfCoverageState=>2,
            EerProtectionTape.OneSideMissingState=>3,EerProtectionTape.PartialUncollectedLaneState=>4,_=>5,
        };
        internal static object[] HoldingValuationLaneProvenance(EerProtectionTape? tape,IEnumerable<(string Symbol,long At,string Reason)> gaps,
            IReadOnlyDictionary<string,EerHop[]>? routes=null)
            =>HoldingValuationLaneProvenanceRows(tape,gaps,routes).GroupBy(x=>x with{At=0})
            .Select(g=>(object)new{g.Key.Symbol,g.Key.Reason,g.Key.LaneProvenanceState,g.Key.BidState,g.Key.AskState,
                g.Key.BidCollectedLanes,g.Key.BidUncollectedLanes,g.Key.AskCollectedLanes,g.Key.AskUncollectedLanes,
                g.Key.BidSourceTicks,g.Key.AskSourceTicks,Clocks=g.Select(x=>x.At).ToArray(),ProviderUnavailabilityProven=false}).ToArray();
        public EerInput Input;
        readonly Dictionary<string,ExactClockIndex<SourceQuote>> tape;
        readonly Dictionary<string,ExactClockIndex<DatedRolloverQuote>> funding;
        readonly Dictionary<string,EerMarket> marketCalendars;
        readonly Dictionary<string,NativeMarketTimeCalendar> marketTimeCalendars;
        public bool MarketTimeFx { get; init; }
        // New conditional research only, exact recovered clocks, never funding or native runtime.
        public IReadOnlyDictionary<(string Asset,long At),NativeOriginalFxRate>? RecoveredFxPoints { get; set; }
        public Dictionary<(string Asset,long At),long> RecoveredFxUses { get; }=new();
        NativeOriginalFxRate? RecoveredPoint(string asset,long at)
        {
            if(RecoveredFxPoints is null||!RecoveredFxPoints.TryGetValue((asset,at),out var rate))return null;
            RecoveredFxUses[(asset,at)]=RecoveredFxUses.GetValueOrDefault((asset,at))+1;
            return rate;
        }
        public decimal IncludeRecoveredFxUpper(string asset,long from,long through,decimal original)
        {
            if(RecoveredFxPoints is null)return original;
            foreach(var pair in RecoveredFxPoints)
                if(pair.Key.Asset==asset&&pair.Key.At>=from&&pair.Key.At<=through)
                    original=Math.Max(original,Math.Max(pair.Value.CreditToEur,pair.Value.DebitToEur));
            return original;
        }
        public NativeReusableValuationRegistry? HeldRegistry { get; init; }
        public EerProtectionTape? ValuationTape { get; init; }
        public Dictionary<string,int> FxEvidenceCounts { get; }=new(StringComparer.Ordinal);
        public Dictionary<string,NativeMarketTimePrice> ClosedPriceWitnesses { get; }=new(StringComparer.Ordinal);
        void FxCount(string reason)=>FxEvidenceCounts[reason]=FxEvidenceCounts.GetValueOrDefault(reason)+1;
        bool reuseCurrentFrames;
        readonly Dictionary<(string Asset,long At,bool Tick),NativeOriginalFxRate?> clockConversions=new();
        readonly Dictionary<(string Symbol,long At,decimal Stress),Ucp1MarketFrame?> protectionMarks=new();
        readonly Dictionary<(string Symbol,long At,string Scenario,decimal Stress),Ucp1MarketFrame?> intentMarks=new();
        readonly Dictionary<(string Symbol,long At),NativeBarWindow[]> transitionWindows=new();
        readonly Dictionary<(string Symbol,long At),NativeBarWindow> familyBarrierHistory=new();

        public void BeginHistoricalClock()
        {
            reuseCurrentFrames=true;
            clockConversions.Clear();
            protectionMarks.Clear();
            intentMarks.Clear();
            transitionWindows.Clear();familyBarrierHistory.Clear();
        }

        public EerEvidence(EerInput input)
        {
            Input=input;
            bool compact=Environment.GetEnvironmentVariable("MXM_ECONOMIC_COMPACT_CLOCK_INDEX")=="1";
            tape=input.Tapes.ToDictionary(m=>m.Name,m=>new ExactClockIndex<SourceQuote>(m.Quotes,q=>q.At,compact),StringComparer.Ordinal);
            funding=input.Tapes.ToDictionary(m=>m.Name,m=>new ExactClockIndex<DatedRolloverQuote>(m.FundingQuotes,q=>q.At,compact),StringComparer.Ordinal);
            if(compact)Console.WriteLine("MXM_EXACT_CLOCK_INDEX "+System.Text.Json.JsonSerializer.Serialize(new {
                Quotes=tape.Values.Sum(x=>(long)x.Count),Funding=funding.Values.Sum(x=>(long)x.Count),
                ReusedQuoteArrays=tape.Values.Count(x=>x.ReusesInput),ReusedFundingArrays=funding.Values.Count(x=>x.ReusesInput),
                ManagedBytes=GC.GetTotalMemory(false),WorkingSetBytes=Environment.WorkingSet}));
            marketCalendars=input.Markets.ToDictionary(m=>m.Market.Name,StringComparer.Ordinal);
            marketTimeCalendars=input.Markets.Where(m=>m.ScheduledClocks is not null&&m.AmbiguousCalendarClocks is not null&&
                m.CalendarStatus is "CONDITIONAL_OFFICIAL_SNAPSHOT" or "PARTIALLY_SUPPORTED_SNAPSHOT" or "SYNTHETIC_COMPLETE_CALENDAR")
                .ToDictionary(m=>m.Market.Name,m=>new NativeMarketTimeCalendar(input.Start,input.End+7*HistoricalDay,
                    m.ScheduledClocks,m.AmbiguousCalendarClocks,EerHash(input.EvidenceManifestSha256+"|"+m.Market.Name)),StringComparer.Ordinal);
        }
        public SourceQuote? At(string name,long at)=>tape.GetValueOrDefault(name)?.At(at);
        public DatedRolloverQuote? FundingAt(string name,long at)=>funding.GetValueOrDefault(name)?.At(at);

        public bool VerifiedClosedNow(string name,long at)
        {
            if(at<Input.Start||at>=Input.End+7*HistoricalDay||marketTimeCalendars.GetValueOrDefault(name)?.Valid!=true||
                marketCalendars.GetValueOrDefault(name) is not {ScheduledClocks:{ } opened,AmbiguousCalendarClocks:{ } ambiguous})return false;
            long grid=at-(at-EurOffset)%EurStep;
            return Array.BinarySearch(opened,grid)<0&&Array.BinarySearch(ambiguous,grid)<0;
        }

        NativeMarketTimePrice? MarketPrice(string name,bool bid,long at,NativeHistoricalFundingPrefix? prefix=null)
        {
            var candidates=new[]{prefix,ValuationTape?.LatestPrefix(name,bid,at),HeldRegistry?.At(name,bid,at)}
                .OfType<NativeHistoricalFundingPrefix>().ToArray();
            if(candidates.GroupBy(p=>p.At).Any(g=>g.Select(p=>p.Price).Distinct().Count()>1))return null;
            prefix=candidates.OrderByDescending(p=>p.At).FirstOrDefault();
            var point=prefix is null?null:NativeMarketTimeFx.Resolve(prefix,at,marketTimeCalendars.GetValueOrDefault(name));
            if(point?.UsedClosedSessions==true)
            {FxCount("VERIFIED_CLOSED_SESSION_PRICE");ClosedPriceWitnesses[FormattableString.Invariant($"{name}/{(bid?"BID":"ASK")}/{at}")]=point;}
            else if(point is null)FxCount("MARKET_TIME_PRICE_UNSUPPORTED");
            return point;
        }

        SourceQuote? FreshRegistryPair(string name,long at)
        {
            var bid=HeldRegistry?.At(name,true,at);var ask=HeldRegistry?.At(name,false,at);
            return bid is not null&&ask is not null&&bid.At<=at&&ask.At<=at&&
                at-bid.At<=30_000L&&at-ask.At<=30_000L&&bid.Price>0m&&ask.Price>=bid.Price
                ?new SourceQuote(at,bid.At,ask.At,bid.Price,ask.Price,null!):null;
        }

        // Valuation-only, opt-in. Combine separately authenticated fresh
        // bid/ask sides, never extend a witness, never bypass a contradiction.
        bool ComposeHeldSides=>Environment.GetEnvironmentVariable("MXM_ECONOMIC_COMPOSE_HELD_SIDES")=="1";
        SourceQuote? ComposedHeldPair(string name,long at,out bool conflict)
        {
            conflict=false;
            var grid=At(name,at);
            (long At,decimal Price)? Side(bool bid,out bool invalid)
            {
                invalid=false;var candidates=new List<(long At,decimal Price)>();
                if(grid is not null)
                {
                    long observed=bid?grid.BidAt:grid.AskAt;decimal price=bid?grid.Bid:grid.Ask;
                    if(observed<=at&&at-observed<=30_000L&&price>0m)candidates.Add((observed,price));
                }
                bool tapeConflict=false,registryConflict=false;
                var tick=ValuationTape?.InspectPrefix(name,bid,at,30_000L,out tapeConflict);
                var registry=HeldRegistry?.InspectAt(name,bid,at,out registryConflict);
                if(tapeConflict||registryConflict){invalid=true;return null;}
                if(tick?.PriceAtCharge(at,30_000L) is decimal t)candidates.Add((tick.At,t));
                if(registry?.PriceAtCharge(at,30_000L) is decimal r)candidates.Add((registry.At,r));
                // Two fully covered latest-prefix witnesses at the same
                // valuation instant must agree, not just at equal timestamps.
                if(tick?.PriceAtCharge(at,30_000L) is decimal tv&&registry?.PriceAtCharge(at,30_000L) is decimal rv&&
                    (tick.At!=registry.At||tv!=rv)){invalid=true;return null;}
                if(candidates.GroupBy(x=>x.At).Any(g=>g.Select(x=>x.Price).Distinct().Count()>1))
                {invalid=true;return null;}
                if(candidates.Count==0)return null;
                return candidates.OrderByDescending(x=>x.At).First();
            }
            var b=Side(true,out bool bc);var a=Side(false,out bool ac);
            conflict=bc||ac;
            if(conflict||b is null||a is null)return null;
            if(a.Value.Price<b.Value.Price){conflict=true;return null;}
            return new(at,b.Value.At,a.Value.At,b.Value.Price,a.Value.Price,null!);
        }
        NativeOriginalFxRate? HeldConversion(string asset,long at)
            =>PrimaryHeldConversion(asset,at)??CoveredSideHeldFx(asset,at)??AlternativeOfficialFx(asset,at,false)??BothCoveredHeldFx(asset,at)??ConditionalMarketTimeHeldFx(asset,at)??FrozenWallTimeHeldFx(asset,at);
        NativeOriginalFxRate? PrimaryHeldConversion(string asset,long at)
        {
            var original=ConversionAt(asset,at,false,ValuationTape);
            if(original is not null||!ComposeHeldSides)return original;
            if(!Input.Routes.TryGetValue(asset,out var route)||route.Length is <1 or >4)return null;
            decimal credit=1m,debit=1m;string current=asset;
            var visited=new HashSet<string>(StringComparer.Ordinal){current};
            foreach(var h in route)
            {
                decimal bid,ask;var q=ComposedHeldPair(h.Symbol,at,out bool conflict);
                if(conflict)return null;
                if(q is not null){bid=q.Bid;ask=q.Ask;}
                else if(VerifiedClosedNow(h.Symbol,at)&&MarketPrice(h.Symbol,true,at) is { } b&&
                    MarketPrice(h.Symbol,false,at) is { } a&&a.Price>=b.Price){bid=b.Price;ask=a.Price;}
                else return null;
                if(string.IsNullOrWhiteSpace(h.BaseAsset)||string.IsNullOrWhiteSpace(h.QuoteAsset)||h.BaseAsset==h.QuoteAsset)return null;
                if(h.BaseAsset==current){credit*=bid;debit*=ask;current=h.QuoteAsset;}
                else if(h.QuoteAsset==current){credit/=ask;debit/=bid;current=h.BaseAsset;}
                else return null;
                if(!visited.Add(current))return null;
            }
            return current=="EUR"&&credit>0m&&debit>=credit?new(credit,debit,route.Select(h=>h.Symbol).ToArray()):null;
        }

        public bool HasValuationPair(string name,long at)
        {
            // Planning only: proven fresh sides are already covered, even when
            // cost/FX remains unresolved. Do not recollect those same sides.
            if(At(name,at) is { } q&&Fresh(q,at,30000L)||ValuationTape?.QuoteAt(name,at) is not null||
                FreshRegistryPair(name,at) is not null)return true;
            if(ComposeHeldSides&&ComposedHeldPair(name,at,out _ ) is not null)return true;
            return VerifiedClosedNow(name,at)&&MarketPrice(name,true,at) is { } bid&&
                MarketPrice(name,false,at) is { } ask&&ask.Price>=bid.Price;
        }

        public sealed record HeldMarkReceipt(string Symbol,long At,string Status,long? BidAt=null,long? AskAt=null,
            string? EvidenceSha256=null,string? RequiredAsset=null,string[]? OfficialRouteSymbols=null,LedgerQuote? Quote=null);
        // Preflight only on a hash-bound original source. Evidence is not an
        // executable frame, a fill, equity, or an authorization to query a broker.
        public HeldMarkReceipt InspectHeldMark(string name,long at,decimal stress=0m,bool includeQuote=false)
        {
            HeldMarkReceipt Missing(string reason,string? asset=null)=>new(name,at,reason,
                RequiredAsset:asset,OfficialRouteSymbols:asset is not null&&Input.Routes.TryGetValue(asset,out var route)?
                    route.Select(x=>x.Symbol).ToArray():null);
            if(!marketCalendars.TryGetValue(name,out var market))return Missing("SOURCE_CONTRACT_NOT_PRESENT");
            if(market.Market.DatedDevelopment is not { } terms)return Missing("MISSING_DATED_TERMS");
            var grid=At(name,at);var tick=ValuationTape?.QuoteAt(name,at);
            if(FreshRegistryPair(name,at) is { } recovered)
            {
                if(tick is not null&&(tick.BidAt==recovered.BidAt&&tick.Bid!=recovered.Bid||
                    tick.AskAt==recovered.AskAt&&tick.Ask!=recovered.Ask))
                    return Missing("CONFLICTING_AUTHENTIC_RECOVERY_PAIR");
                if(grid is not null&&(grid.BidAt==recovered.BidAt&&grid.Bid!=recovered.Bid||
                    grid.AskAt==recovered.AskAt&&grid.Ask!=recovered.Ask))
                    return Missing("CONFLICTING_AUTHENTIC_RECOVERY_PAIR");
                if(tick is null||Math.Min(recovered.BidAt,recovered.AskAt)>Math.Min(tick.BidAt,tick.AskAt))tick=recovered;
            }
            if(grid is not null&&!Fresh(grid,at,30_000L))grid=null;
            if(tick is not null&&!Fresh(tick,at,30_000L))tick=null;
            if(grid is not null&&tick is not null&&
                (grid.BidAt==tick.BidAt&&grid.Bid!=tick.Bid||grid.AskAt==tick.AskAt&&grid.Ask!=tick.Ask))
                return Missing("CONFLICTING_AUTHENTIC_PAIR");
            var fresh=grid is null?tick:tick is null?grid:
                Math.Min(grid.BidAt,grid.AskAt)>=Math.Min(tick.BidAt,tick.AskAt)?grid:tick;
            bool composed=false,coveredSide=false;
            if(fresh is null&&ComposeHeldSides)
            {
                fresh=ComposedHeldPair(name,at,out bool conflict);
                if(conflict)return Missing("CONFLICTING_AUTHENTIC_COMPOSED_SIDES");
                composed=fresh is not null;
            }
            if(fresh is null&&CoveredSideRecoveryEnabled)
            {
                fresh=CoveredStablePair(name,at,out bool conflict);
                if(conflict)return Missing("CONFLICTING_AUTHENTIC_COVERED_SIDES");
                coveredSide=fresh is not null;
            }
            if(fresh is null&&AllowBothCoveredHeldMarks)
            {
                fresh=CoveredStablePair(name,at,out bool conflict,allowBoth:true);
                if(conflict)return Missing("CONFLICTING_AUTHENTIC_BOTH_COVERED_SIDES");
                coveredSide=fresh is not null;
            }
            bool marketTimeConditional=false;
            if(fresh is null&&AllowConditionalMarketTimeHeldMarks&&!VerifiedClosedNow(name,at))
            {
                fresh=ConditionalMarketTimePair(name,at,out bool conflict);
                if(conflict)return Missing("CONFLICTING_AUTHENTIC_MARKET_TIME_PREFIX");
                marketTimeConditional=fresh is not null;
            }
            decimal bid,ask;long bidAt,askAt;string basis;
            if(fresh is not null)
            {bid=fresh.Bid;ask=fresh.Ask;bidAt=fresh.BidAt;askAt=fresh.AskAt;basis=marketTimeConditional?"CONDITIONAL_MARKET_TIME_LATEST_PREFIX_NO_EXECUTION":coveredSide?
                (at-bidAt>30_000L&&at-askAt>30_000L?
                "CONDITIONAL_BOTH_LATEST_COVERED_SIDES_NO_EXECUTION":"AUTHENTIC_LATEST_COVERED_SIDE_WITH_FRESH_OPPOSITE"):composed?"AUTHENTIC_COMPOSED_FRESH_SIDES":"AUTHENTIC_FRESH_PAIR";}
            else
            {
                if(marketTimeCalendars.GetValueOrDefault(name)?.Valid!=true)
                    return Missing("MISSING_OR_INVALID_CONTRACT_CALENDAR");
                if(!VerifiedClosedNow(name,at))return Missing("NO_FRESH_PAIR_AT_OPEN_OR_AMBIGUOUS_CLOCK");
                var fundingPoint=FundingAt(name,at);
                var tapeBid=MarketPrice(name,true,at);var tapeAsk=MarketPrice(name,false,at);
                var fundBid=fundingPoint?.LatestBidPrefix is { } bp?MarketPrice(name,true,at,bp):null;
                var fundAsk=fundingPoint?.LatestAskPrefix is { } ap?MarketPrice(name,false,at,ap):null;
                if(tapeBid is not null&&fundBid is not null&&tapeBid.ObservedAt==fundBid.ObservedAt&&tapeBid.Price!=fundBid.Price||
                   tapeAsk is not null&&fundAsk is not null&&tapeAsk.ObservedAt==fundAsk.ObservedAt&&tapeAsk.Price!=fundAsk.Price)
                    return Missing("CONFLICTING_AUTHENTIC_PREFIX");
                var b=fundBid is not null&&(tapeBid is null||fundBid.ObservedAt>tapeBid.ObservedAt)?fundBid:tapeBid;
                var a=fundAsk is not null&&(tapeAsk is null||fundAsk.ObservedAt>tapeAsk.ObservedAt)?fundAsk:tapeAsk;
                if(b is null||a is null)return Missing(b is null&&a is null?"MISSING_BOTH_CLOSED_PREFIXES":
                    b is null?"MISSING_CLOSED_BID_PREFIX":"MISSING_CLOSED_ASK_PREFIX");
                bid=b.Price;ask=a.Price;bidAt=b.ObservedAt;askAt=a.ObservedAt;basis="AUTHENTIC_CALENDAR_CONDITIONAL_PAIR";
            }
            if(bid<=0m||ask<bid||bidAt>at||askAt>at)return Missing("INCONSISTENT_PAIR");
            var c=terms.Contract;
            var fx=HeldConversion(c.QuoteAsset,at);
            if(fx is null)return Missing("MISSING_QUOTE_CONVERSION",c.QuoteAsset);
            var usd=HeldConversion("USD",at);
            var min=c.MinimumCommissionAsset is { } a0?HeldConversion(a0,at):null;
            decimal margin=terms.Margin.Where(x=>x.Units>0m).Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max();
            if(margin<=0m)return Missing("MISSING_MARGIN");
            try
            {
                var mark=NativeBrokerContractCosts.QuoteBothDirections(c,new(at,bid,ask,fx.CreditToEur,fx.DebitToEur,
                    usd?.DebitToEur??0m,min?.DebitToEur,margin*c.MinimumUnits,c.MinimumUnits,0m)).Quote;
                decimal slip=(ask-bid)*stress;
                mark=mark with {LiquidationSlippagePerSide=slip,ExitFeePerUnit=mark.ExitFeePerUnit*(1m+stress),
                    ExitFeeFloor=mark.ExitFeeFloor*(1m+stress),SellFeePerUnit=mark.SellFeePerUnit*(1m+stress)};
                string witness=GeneralSha(JsonSerializer.SerializeToUtf8Bytes(new{
                    name,at,bidAt,askAt,basis,terms.Digest,Input.EvidenceManifestSha256,Mark=mark},Json));
                return new(name,at,basis,bidAt,askAt,witness,Quote:includeQuote?mark:null);
            }
            catch(ArgumentException){return Missing("CONTRACT_COST_OR_COMMISSION_ROUTE_UNSUPPORTED");}
        }

        // Disabled for all existing frozen studies. This recovers only a
        // hash-bound, verified closed-session valuation through the existing
        // common prefix resolver; it cannot supply an executable frame.
        public bool RecoverClosedFundingPrefixHoldingMarks { get; init; }
        public LedgerQuote[] HoldingValuations(NativeUnifiedPortfolioEngine book,Ucp1Frame frame,decimal stress)
        {
            if(!MarketTimeFx)return Array.Empty<LedgerQuote>();
            var observed=frame.Markets.Select(m=>m.Symbol).ToHashSet(StringComparer.Ordinal);
            var quotes=new List<LedgerQuote>();
            foreach(string name in book.ProtectionWatches().Select(w=>w.Symbol).Distinct(StringComparer.Ordinal))
            {
                void Gap(string reason)
                {
                    bool between=frame.Protection?.BetweenDecisions==true;
                    if(CaptureHoldingValuationGaps&&(!between||CaptureBetweenDecisionValuationGaps))
                        holdingValuationGaps.Add((name,frame.At,HoldingGapReason(between,reason)));
                }
                if(observed.Contains(name))continue;
                // Only the new registered experiment enables this path. An
                // authenticated prefix can price an already held position but
                // cannot create a market frame, signal or fill. Conflicts stay unknown.
                if(RecoverFreshRegistryHoldingMarks&&FreshRegistryPair(name,frame.At) is not null)
                {
                    var mark=InspectHeldMark(name,frame.At,stress,includeQuote:true);
                    if(mark.Quote is { } recoveredQuote)
                    {
                        quotes.Add(recoveredQuote);
                        FxCount("FRESH_HELD_REGISTRY_VALUATION_NO_EXECUTION");
                    }
                    else Gap("REGISTRY_HELD_"+mark.Status);
                    continue;
                }
                // An authenticated fresh tape mark is usable for held valuation only,
                // even when no complete executable market frame exists. Never create
                // a signal, execution or a synthetic price from a missing frame.
                if(RecoverFreshHoldingMarks&&ValuationTape is { } observedTape&&
                    marketCalendars.TryGetValue(name,out var holdingMarket)&&
                    ProtectionMark(observedTape,holdingMarket,frame.At,stress) is { } fresh)
                {
                    quotes.Add(fresh.Quote);
                    FxCount("FRESH_HELD_TAPE_VALUATION_NO_EXECUTION");
                    continue;
                }
                if(!marketCalendars.TryGetValue(name,out var m)||m.ScheduledClocks is null||m.AmbiguousCalendarClocks is null)
                {Gap("MISSING_CONTRACT_CALENDAR");continue;}
                if(!VerifiedClosedNow(name,frame.At))
                {Gap("NO_EXECUTABLE_FRAME_AND_NOT_VERIFIED_CLOSED");continue;}
                var bid=MarketPrice(name,true,frame.At);
                if(!CaptureBetweenDecisionValuationGaps&&bid is null){Gap("MISSING_CLOSED_BID_WITNESS");continue;}
                var ask=MarketPrice(name,false,frame.At);
                if(RecoverClosedFundingPrefixHoldingMarks&&(bid is null||ask is null))
                {
                    var recovered=InspectHeldMark(name,frame.At,stress,includeQuote:true);
                    if(recovered.Status=="AUTHENTIC_CALENDAR_CONDITIONAL_PAIR"&&recovered.Quote is { } conditional)
                    {
                        quotes.Add(conditional);
                        FxCount("CLOSED_FUNDING_PREFIX_CONDITIONAL_VALUATION_NO_EXECUTION");
                        continue;
                    }
                    Gap("CLOSED_PREFIX_RECOVERY_"+recovered.Status);
                }
                if(bid is null)Gap("MISSING_CLOSED_BID_WITNESS");
                if(ask is null)Gap("MISSING_CLOSED_ASK_WITNESS");
                if(bid is null||ask is null)continue;
                if(ask.Price<bid.Price){Gap("INCONSISTENT_CLOSED_MARK");continue;}
                if(m.Market.DatedDevelopment is not { } terms){Gap("MISSING_DATED_TERMS");continue;}
                if(ConversionAt(terms.Contract.QuoteAsset,frame.At,false,ValuationTape) is not { } fx)
                {Gap("MISSING_QUOTE_CONVERSION:"+terms.Contract.QuoteAsset);continue;}
                var usd=ConversionAt("USD",frame.At,false,ValuationTape);
                var min=terms.Contract.MinimumCommissionAsset is { } fee?ConversionAt(fee,frame.At,false,ValuationTape):null;
                decimal margin=terms.Margin.Where(x=>x.Units>0).Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max();
                if(margin<=0m){Gap("MISSING_MARGIN");continue;}
                try
                {
                    decimal slip=(ask.Price-bid.Price)*stress;
                    var q=NativeBrokerContractCosts.QuoteBothDirections(terms.Contract,new(frame.At,bid.Price,ask.Price,
                        fx.CreditToEur,fx.DebitToEur,usd?.DebitToEur??0m,min?.DebitToEur,margin*terms.Contract.MinimumUnits,
                        terms.Contract.MinimumUnits,slip)).Quote;
                    quotes.Add(q with {LiquidationSlippagePerSide=slip,ExitFeePerUnit=q.ExitFeePerUnit*(1m+stress),
                        ExitFeeFloor=q.ExitFeeFloor*(1m+stress),SellFeePerUnit=q.SellFeePerUnit*(1m+stress)});
                    FxCount("CLOSED_HOLDING_CONDITIONAL_VALUATION_NO_EXECUTION");
                }
                catch(ArgumentException){FxCount("CLOSED_HOLDING_COST_UNSUPPORTED");Gap("CLOSED_HOLDING_COST_UNSUPPORTED");}
            }
            return quotes.ToArray();
        }

        NativeBarWindow? ExtendedBarrierHistory(SourceMarket market,long at)
        {
            if(!CaptureExtendedFamilyBarrierHistory)return null;
            if(familyBarrierHistory.TryGetValue((market.Name,at),out var cached))return cached;
            var bars=market.H1;int lo=0,hi=bars.Length;
            while(lo<hi){int mid=lo+(hi-lo)/2;if(bars[mid].CloseAt<at)lo=mid+1;else hi=mid;}
            var rows=bars[Math.Max(0,lo-288)..lo];
            var result=new NativeBarWindow(NativeBarTimeframe.H1,288,rows.LastOrDefault()?.CloseAt??0,at,
                "AUTHENTIC_DEDICATED_BARRIER_HISTORY",rows.Length>=144?NativeBarStatus.Ready:NativeBarStatus.InsufficientHistory,rows);
            familyBarrierHistory.Add((market.Name,at),result);return result;
        }

        NativeBarWindow[]? TransitionWindows(SourceMarket market,long at)
        {
            if(!Input.ExtendedEconomicContext)return null;
            if(transitionWindows.TryGetValue((market.Name,at),out var cached))return cached;
            NativeBarWindow Window(NativeBarTimeframe tf,NativeClosedMarketBar[] bars)
            {
                int lo=0,hi=bars.Length;
                while(lo<hi){int mid=lo+(hi-lo)/2;if(bars[mid].CloseAt<at)lo=mid+1;else hi=mid;}
                int requested=CaptureFamilyBarrierWindows&&tf==NativeBarTimeframe.M15?288:72;
                var rows=bars[Math.Max(0,lo-requested)..lo];
                return new(tf,requested,rows.LastOrDefault()?.CloseAt??0,at,"AUTHENTIC_EXTENDED_TRANSITION_CONTEXT",
                    rows.Length>=24?NativeBarStatus.Ready:NativeBarStatus.InsufficientHistory,rows);
            }
            var result=new[]{Window(NativeBarTimeframe.H1,market.H1),Window(NativeBarTimeframe.M15,market.M15),Window(NativeBarTimeframe.M5,market.M5)};
            transitionWindows.Add((market.Name,at),result);
            return result;
        }
        SourceQuote? LastClosedSessionMark(string name,long at)
        {
            if(marketCalendars.GetValueOrDefault(name) is not { ClosedRolloverClocks:{ } closed,ScheduledClocks:{ } schedule } market ||
               Array.BinarySearch(closed,at)<0)return null;
            int previous=Array.BinarySearch(schedule,at);
            if(previous>=0||~previous==0)return null;
            long clock=schedule[(~previous)-1];
            if(market.AmbiguousCalendarClocks is { Length:>0 } unclear)
            {
                int first=Array.BinarySearch(unclear,clock);
                if(first<0)first=~first;
                if(first<unclear.Length&&unclear[first]<=at)return null;
            }
            var prior=At(name,clock);
            return prior is not null&&Fresh(prior,clock,30_000L)?prior:null;
        }

        public NativeOriginalFxRate? ConversionAt(string asset,long at,bool charge,EerProtectionTape? protection=null,
            Dictionary<(string Symbol,long ChargeAt),long>? priorClocks=null)
        {
            if(!reuseCurrentFrames||charge)
                return SourceConversionAt(asset,at,charge,protection,priorClocks)??
                    (charge?AlternativeOfficialFx(asset,at,true):RecoveredPoint(asset,at));
            var key=(asset,at,protection is not null);
            if(!clockConversions.TryGetValue(key,out var rate))
                clockConversions.Add(key,rate=SourceConversionAt(asset,at,false,protection,null)??RecoveredPoint(asset,at));
            return rate;
        }

        NativeOriginalFxRate? SourceConversionAt(string asset,long at,bool charge,EerProtectionTape? protection,
            Dictionary<(string Symbol,long ChargeAt),long>? priorClocks)
        {
            if(asset=="EUR")return new(1m,1m,Array.Empty<string>());
            if(!Input.Routes.TryGetValue(asset,out var route)||route.Length is <1 or >4)return null;
            decimal credit=1m,debit=1m; string current=asset;
            var visited=new HashSet<string>(StringComparer.Ordinal){current};
            var hops=new List<NativeOriginalFxHop>();
            foreach(var h in route)
            {
                decimal bid,ask;
                if(charge)
                {
                    var q=FundingAt(h.Symbol,at);
                    if(q?.FundingPrice(false,7_200_000L,7_200_000L) is decimal fb&&
                       q.FundingPrice(true,7_200_000L,7_200_000L) is decimal fa&&fa>=fb)
                    {bid=fb;ask=fa;}
                    else if(priorClocks is not null && LastClosedSessionMark(h.Symbol,at) is { } prior)
                    {bid=prior.Bid;ask=prior.Ask;priorClocks[(h.Symbol,at)]=prior.At;}
                    else if(MarketTimeFx&&MarketPrice(h.Symbol,true,at,q?.LatestBidPrefix) is { } mb&&
                        MarketPrice(h.Symbol,false,at,q?.LatestAskPrefix) is { } ma&&ma.Price>=mb.Price)
                    {bid=mb.Price;ask=ma.Price;}
                    else return null;
                }
                else
                {
                    var q=protection?.QuoteAt(h.Symbol,at)??(MarketTimeFx?ValuationTape?.QuoteAt(h.Symbol,at):null)??At(h.Symbol,at);
                    if(HeldRegistry?.At(h.Symbol,true,at) is { } rbid&&HeldRegistry?.At(h.Symbol,false,at) is { } rask&&
                        at-rbid.At<=30_000L&&at-rask.At<=30_000L&&rask.Price>=rbid.Price)
                        q=new SourceQuote(at,rbid.At,rask.At,rbid.Price,rask.Price,null!);
                    if(q is null && protection is not null)
                        q=At(h.Symbol,(at-EurOffset)/EurStep*EurStep+EurOffset);
                    if(q is not null&&Fresh(q,at,30_000L))
                    {bid=q.Bid;ask=q.Ask;hops.Add(new(h.Symbol,h.BaseAsset,h.QuoteAsset,Math.Min(q.BidAt,q.AskAt),bid,ask,true));}
                    else if(MarketTimeFx&&VerifiedClosedNow(h.Symbol,at)&&MarketPrice(h.Symbol,true,at) is { } mb&&MarketPrice(h.Symbol,false,at) is { } ma&&ma.Price>=mb.Price)
                    {bid=mb.Price;ask=ma.Price;}
                    else return null;
                }
                if(string.IsNullOrWhiteSpace(h.BaseAsset)||string.IsNullOrWhiteSpace(h.QuoteAsset)||h.BaseAsset==h.QuoteAsset)return null;
                if(h.BaseAsset==current){credit*=bid;debit*=ask;current=h.QuoteAsset;}
                else if(h.QuoteAsset==current){credit/=ask;debit/=bid;current=h.BaseAsset;}
                else return null;
                if(!visited.Add(current))return null;
            }
            if(current!="EUR"||credit<=0m||debit<credit)return null;
            return charge||MarketTimeFx?new(credit,debit,route.Select(h=>h.Symbol).ToArray()):
                NativeBrokerContractCosts.ComposeCausalQuoteToEur(asset,at,hops);
        }
        // Same two accepted FX evidence paths as SourceConversionAt. Only
        // request missing sides when neither complete pair is available.
        public string[] MissingFundingFxSides(string name,long at)
        {
            var q=FundingAt(name,at);
            var fb=q?.FundingPrice(false,7_200_000L,7_200_000L);
            var fa=q?.FundingPrice(true,7_200_000L,7_200_000L);
            if(fb is decimal b&&fa is decimal a&&a>=b)return Array.Empty<string>();
            var mb=MarketTimeFx?MarketPrice(name,true,at,q?.LatestBidPrefix):null;
            var ma=MarketTimeFx?MarketPrice(name,false,at,q?.LatestAskPrefix):null;
            if(mb is not null&&ma is not null&&ma.Price>=mb.Price)return Array.Empty<string>();
            // Preserve contradictory existing quotes as a gap, not a new rate.
            if(fb.HasValue&&fa.HasValue)return Array.Empty<string>();
            var sides=new List<string>();
            if(!fb.HasValue)sides.Add("BID");
            if(!fa.HasValue)sides.Add("ASK");
            return sides.ToArray();
        }

        public NativeObservedRolloverQuote Charge(string name,string asset,long at,
            Dictionary<(string Symbol,long ChargeAt),long>? priorClocks=null)
        {
            var q=FundingAt(name,at);
            decimal? bid=q?.FundingPrice(false,7_200_000L,345_600_000L);
            if(bid is null && priorClocks is not null && LastClosedSessionMark(name,at) is { } prior)
            {bid=prior.Bid;priorClocks[(name,at)]=prior.At;}
            if(bid is null&&MarketTimeFx)bid=MarketPrice(name,true,at,q?.LatestBidPrefix)?.Price;
            return new(bid,ConversionAt(asset,at,true,priorClocks:priorClocks));
        }

        public decimal? ModeledFunding(DatedEurTerms terms,NativeFundingExposure exposure,long through,
            Dictionary<(string Symbol,long ChargeAt),long>? priorClocks=null)
        {
            try {return Financing(terms,exposure.FromExclusive,through,exposure.Side,exposure.Units,
                charge=>Charge(exposure.Symbol,terms.Contract.QuoteAsset,charge,priorClocks),exposure.EconomicOpenedAt);}
            catch(ArgumentException){return null;}
        }
        public Ucp1MarketFrame? Frame(EerStream stream,long at,string scenario,decimal stress,bool general=false)
        {
            var m=stream.Source.Market;
            if(stream.Source.ScheduledClocks is null)
            {stream.Mark(at,general?stream.Source.CalendarStatus??"CALENDAR_NOT_COLLECTED":"UNKNOWN_OFFICIAL_SCHEDULE");return null;}
            if(general&&stream.Source.AmbiguousCalendarClocks is { } unclear&&Array.BinarySearch(unclear,at)>=0)
            {stream.Mark(at,"OFFICIAL_HOLIDAY_BOUNDS_AMBIGUOUS");return null;}
            long? next=stream.Next(at);
            if(next is null){stream.Mark(at,"SCHEDULE_CLOSED_OR_END");return null;}
            var q=At(m.Name,at);
            if(q is null||!Fresh(q,at,30_000L)){stream.Mark(at,"OPEN_SCHEDULE_MISSING_QUOTE");return null;}
            if(m.DatedDevelopment is not { } t||t.TradingMode!=0||m.EnabledAtCapture!=true)
            {stream.Mark(at,"CONTRACT_OR_TRADING_MODE");return null;}
            if(t.Margin.Length==0){stream.Mark(at,"MISSING_MARGIN");return null;}
            var c=t.Contract;
            var fx=ConversionAt(c.QuoteAsset,at,false);
            if(fx is null){stream.Mark(at,"MISSING_QUOTE_CONVERSION");return null;}
            var usd=ConversionAt("USD",at,false);
            var minFee=c.MinimumCommissionAsset is { } a?ConversionAt(a,at,false):null;
            decimal perUnit=t.Margin.Where(x=>x.Units>0m).Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max();
            if(perUnit<=0m){stream.Mark(at,"NONPOSITIVE_MARGIN");return null;}
            decimal slip=(q.Ask-q.Bid)*stress;
            decimal costMultiple=1m+stress;
            LedgerQuote quote;
            try
            {
                quote=NativeBrokerContractCosts.QuoteBothDirections(c,new(at,q.Bid,q.Ask,fx.CreditToEur,fx.DebitToEur,
                    usd?.DebitToEur??0m,minFee?.DebitToEur,perUnit*c.MinimumUnits,c.MinimumUnits,slip)).Quote
                    with {LiquidationSlippagePerSide=slip};
                quote=quote with {ExitFeePerUnit=quote.ExitFeePerUnit*costMultiple,
                    ExitFeeFloor=quote.ExitFeeFloor*costMultiple,SellFeePerUnit=quote.SellFeePerUnit*costMultiple};
            }
            catch(ArgumentException){stream.Mark(at,"COMMISSION_OR_VOLUME_ROUTE_UNSUPPORTED");return null;}
            var margins=DatedMargins(t);
            long fundingThrough=MinimumFundingHorizonMs>0?
                stream.AtOrAfter(at+MinimumFundingHorizonMs,at)??next.Value:next.Value;
            var offers=ManagementFunding(margins,t,m.Name,at,fundingThrough,scenario,stress,q.Bid,fx);
            if(offers.Length==0)stream.Count("UNKNOWN_SCENARIO_CARRY");
            else stream.Count(next.Value>at+EurStep?"CLOSURE_CARRY_RESERVED":"CARRY_RESERVED");
            var context=DatedEurContext(m,q);
            foreach(var w in context.Windows)stream.Count(w.Timeframe+"_"+w.Status);
            stream.Mark(at,"MONETARY_FRAME");
            return new(m.Name,quote,c,context.For(NativeBarTimeframe.M5).Bars,context.For(NativeBarTimeframe.M15).Bars,
                slip,"AUTHENTIC_QUOTES_EXPLICIT_RETROSPECTIVE_TERMS_SCENARIO")
                {ClosedBars=context,RecoveryForecast=Recovery(m,at,context),RecoveryRidge=Ridge(m,at),EconomicTransitionWindows=TransitionWindows(m,at),ExtendedFamilyBarrierHistory=ExtendedBarrierHistory(m,at),OfficialAssetClass=m.OfficialAssetClass,EurDatedMarginScenario=true,
                 EurMargins=margins,FundingOffers=offers,EurTickSize=general?m.TickSize:null};
        }
        public void Advance(NativeUnifiedPortfolioEngine book,Ucp1Frame frame,
            Dictionary<string,EerStream> markets,string scenario,decimal stress)
        {
            var evidence=new List<NativeAccruedFundingEvidence>();
            foreach(var x in book.FundingEvidenceWindows())
            {
                long through=x.ClosedAt??frame.At;
                if(through<=x.FromExclusive||markets[x.Symbol].Source.Market.DatedDevelopment is not { } terms)continue;
                var prior=book.UsesClosedSessionFundingQuotes?new Dictionary<(string Symbol,long ChargeAt),long>():null;
                decimal? accrued=ModeledFunding(terms,x,through,prior);
                if(accrued is decimal amount)
                {
                    string provenance=prior is { Count:>0 }?"|CLOSED_SESSION|"+string.Join("|",prior
                        .OrderBy(p=>p.Key.Symbol,StringComparer.Ordinal).ThenBy(p=>p.Key.ChargeAt)
                        .Select(p=>FormattableString.Invariant($"{p.Key.Symbol}/{p.Key.ChargeAt}/{p.Value}"))):"";
                    evidence.Add(new(x.PositionId,x.Symbol,x.Side,x.Units,x.FromExclusive,through,frame.At,null,null,
                        EerHash(scenario+"|"+terms.Digest+"|"+x.PositionId+"|"+x.FromExclusive+"|"+through+provenance+
                            (x.EconomicOpenedAt is long opened?"|ECONOMIC_OPEN|"+opened:"")))
                        {ScenarioId=scenario,ConditionalSignedEur=amount<0m?amount*(1m+stress):amount,
                         SourceAcquiredAt=Input.SourceAcquiredAt,EconomicOpenedAt=x.EconomicOpenedAt});
                }
            }
            if(book.UsesEconomicFundingIdentity)
            {
                var active=book.FundingExposureSnapshot().Where(x=>x.ClosedAt is null).ToLookup(x=>x.Symbol,StringComparer.Ordinal);
                frame=frame with {Markets=frame.Markets.Select(m=>m with {FundingOffers=EconomicFundingOffers(m,markets[m.Symbol],active[m.Symbol],frame.At,scenario,stress)}).ToArray()};
            }
            book.Advance(frame with {FundingEvidence=evidence.ToArray(),
                ConditionalHoldingValuations=MarketTimeFx?HoldingValuations(book,frame,stress):frame.ConditionalHoldingValuations});
        }

        public Ucp1MarketFrame? ProtectionMark(EerProtectionTape tape,EerMarket market,long at,decimal stress)
        {
            if(!reuseCurrentFrames)return BuildProtectionMark(tape,market,at,stress);
            var key=(market.Market.Name,at,stress);
            if(!protectionMarks.TryGetValue(key,out var mark))
                protectionMarks.Add(key,mark=BuildProtectionMark(tape,market,at,stress));
            return mark;
        }

        Ucp1MarketFrame? BuildProtectionMark(EerProtectionTape tape,EerMarket market,long at,decimal stress)
        {
            if(market.Market.DatedDevelopment is not { } terms || tape.QuoteAt(market.Market.Name,at) is not { } q)
                return null;
            var contract=terms.Contract;
            var fx=ConversionAt(contract.QuoteAsset,at,false,tape);
            if(fx is null)return null;
            var usd=ConversionAt("USD",at,false,tape);
            var minFee=contract.MinimumCommissionAsset is { } a?ConversionAt(a,at,false,tape):null;
            decimal perUnit=terms.Margin.Where(x=>x.Units>0m)
                .Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max();
            if(perUnit<=0m)return null;
            decimal slip=(q.Ask-q.Bid)*stress;
            decimal costMultiple=1m+stress;
            try
            {
                var quote=NativeBrokerContractCosts.QuoteBothDirections(contract,new(at,q.Bid,q.Ask,fx.CreditToEur,fx.DebitToEur,
                    usd?.DebitToEur??0m,minFee?.DebitToEur,perUnit*contract.MinimumUnits,contract.MinimumUnits,slip)).Quote;
                return new(market.Market.Name,quote with
                {
                    LiquidationSlippagePerSide=slip,ExitFeePerUnit=quote.ExitFeePerUnit*costMultiple,
                    ExitFeeFloor=quote.ExitFeeFloor*costMultiple,SellFeePerUnit=quote.SellFeePerUnit*costMultiple
                },contract,Array.Empty<NativeClosedMarketBar>(),Array.Empty<NativeClosedMarketBar>(),slip,
                    "OBSERVED_TICK_CONDITIONAL_MONETARY_TERMS");
            }
            catch(ArgumentException){return null;}
        }

        public Ucp1MarketFrame? IntentEntryMark(EerProtectionTape tape,EerStream stream,long at,
            string scenario,decimal stress)
        {
            if(!reuseCurrentFrames)return BuildIntentEntryMark(tape,stream,at,scenario,stress);
            var key=(stream.Source.Market.Name,at,scenario,stress);
            if(!intentMarks.TryGetValue(key,out var mark))
                intentMarks.Add(key,mark=BuildIntentEntryMark(tape,stream,at,scenario,stress));
            return mark;
        }

        Ucp1MarketFrame? BuildIntentEntryMark(EerProtectionTape tape,EerStream stream,long at,
            string scenario,decimal stress)
        {
            var market=stream.Source.Market;
            if(ProtectionMark(tape,stream.Source,at,stress) is not { } seen ||
                tape.QuoteAt(market.Name,at) is not { } q ||
                market.DatedDevelopment is not { TradingMode:0 } terms || market.EnabledAtCapture!=true ||
                stream.AtOrAfter(at+EurStep,at) is not long through)return null;
            var fx=ConversionAt(terms.Contract.QuoteAsset,at,false,tape)!;
            var margins=DatedMargins(terms);
            var context=DatedEurContext(market,q);
            return seen with
            {
                M5=context.For(NativeBarTimeframe.M5).Bars,M15=context.For(NativeBarTimeframe.M15).Bars,
                ClosedBars=context,EconomicTransitionWindows=TransitionWindows(market,at),ExtendedFamilyBarrierHistory=ExtendedBarrierHistory(market,at),OfficialAssetClass=market.OfficialAssetClass,EurDatedMarginScenario=true,
                EurMargins=margins,FundingOffers=ManagementFunding(margins,terms,market.Name,at,
                    MinimumFundingHorizonMs>0?stream.AtOrAfter(at+MinimumFundingHorizonMs,at)??through:through,scenario,stress,q.Bid,fx),
                EurTickSize=market.TickSize
            };
        }

        static NativeEurMarginObservation[] DatedMargins(DatedEurTerms t)=>t.Margin.SelectMany(x=>new[]{
            new NativeEurMarginObservation(1,x.Units,x.BuyMargin,t.Contract.ObservedAtUtcMs,t.Digest),
            new NativeEurMarginObservation(-1,x.Units,x.SellMargin,t.Contract.ObservedAtUtcMs,t.Digest)})
            .Where(x=>x.MarginEur>0m&&(x.Side>0||t.ShortAllowed)).ToArray();

        static NativeFundingOfferEvidence[] EconomicFundingOffers(Ucp1MarketFrame market,EerStream stream,
            IEnumerable<NativeFundingExposure> held,long at,string scenario,decimal stress)
        {
            if(stream.Source.Market.DatedDevelopment is not { } terms||
                stream.AtOrAfter(at+1L,at) is not long next||
                stream.AtOrAfter(at+EurStep,at) is not long minCovered)return Array.Empty<NativeFundingOfferEvidence>();
            // Actual next possible management clock is distinct from the
            // supported contractual coverage endpoint. Do not invent a clock.
            var ends=new[]{(long?)minCovered,stream.AtOrAfter(at+3_600_000L,at),stream.AtOrAfter(at+14_400_000L,at)}
                .OfType<long>().Where(t=>t>=next&&t>=minCovered).Distinct().OrderBy(t=>t).ToArray();
            var offers=new List<NativeFundingOfferEvidence>();
            void Offer(int side,decimal units,string? position,long opened)
            {
                foreach(long end in ends)
                {
                    decimal? signed;
                    try
                    {
                        // Only provable no-charge or fixed quote-EUR PIPS/POINTS
                        // can be bounded without a future FX/price witness.
                        var clocks=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(terms.Contract,at,end,side,units,terms.AccountSwapFree,opened);
                        if(clocks is null)continue;
                        signed=clocks.Length==0?0m:
                            terms.Contract.QuoteAsset=="EUR"&&terms.Contract.SwapCalculationType is 0 or 2?
                            Financing(terms,at,end,side,units,_=>new(null,new NativeOriginalFxRate(1m,1m,Array.Empty<string>())),opened):null;
                    }
                    catch(ArgumentException){continue;}
                    if(signed is not decimal amount)continue;
                    decimal stressed=amount<0m?amount*(1m+stress):amount;
                    offers.Add(new(market.Symbol,side,units,terms.Contract.ObservedAtUtcMs,terms.Contract.ObservedAtUtcMs,
                        next,end,Math.Max(0m,-stressed),EerHash(FormattableString.Invariant($"{scenario}|{terms.Digest}|{market.Symbol}|{side}|{units}|{position}|{opened}|{at}|{next}|{end}")))
                        {ScenarioId=scenario,PositionId=position,EconomicOpenedAt=opened,CoveredFromExclusive=at,ConditionalSignedEur=stressed});
                }
            }
            foreach(var margin in DatedMargins(terms))Offer(margin.Side,margin.Units,null,at);
            foreach(var exposure in held)
                if(exposure.EconomicOpenedAt is long opened)
                    foreach(decimal units in DatedMargins(terms).Where(m=>m.Side==exposure.Side&&m.Units<=exposure.Units).Select(m=>m.Units).Append(exposure.Units).Distinct())
                        Offer(exposure.Side,units,exposure.PositionId,opened);
            return offers.ToArray();
        }

        static NativeFundingOfferEvidence[] ManagementFunding(NativeEurMarginObservation[] margins,DatedEurTerms terms,
            string symbol,long at,long next,string scenario,decimal stress,decimal bid,NativeOriginalFxRate rate)
        {
            var offers=new List<NativeFundingOfferEvidence>();
            foreach(var margin in margins)
            {
                decimal? amount;
                try {amount=Financing(terms,at,next,margin.Side,margin.Units,_=>new(bid,rate));}
                catch(ArgumentException){amount=null;}
                if(amount is decimal fundingDebit)offers.Add(new(symbol,margin.Side,margin.Units,
                    terms.Contract.ObservedAtUtcMs,terms.Contract.ObservedAtUtcMs,next,next,
                    Math.Max(0m,-fundingDebit)*(1m+stress),EerHash(scenario+"|"+terms.Digest+"|"+at+"|"+next))
                    {ScenarioId=scenario});
            }
            return offers.ToArray();
        }
    }

    static object EerBook(string policy,NativeUnifiedPortfolioEngine book,long start,long end,NativeEurCalibration? calibration,
        Dictionary<string,EerStream> streams)
    {
        var trips=book.CompleteModelTrips;
        var reconciled=book.ReconciledModelEpisodes.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
        var used=calibration?.Outcomes.Select(x=>x.PositionId).ToHashSet(StringComparer.Ordinal);
        var curve=book.CommonBookEquityPath;
        var risk=curve.Where(x=>x.FundingCapital?.ConditionalEquityEur is >0m)
            .Where(x=>x.UsedMarginEur.HasValue).Select(x=>(x.UsedMarginEur!.Value+x.FundingCapital!.PendingOpenMarginEur)/x.FundingCapital.ConditionalEquityEur!.Value).ToArray();
        var unknown=curve.Where(x=>x.FundingCapital?.ConditionalEquityEur is null).Select(x=>x.At).OrderBy(x=>x).ToArray();
        int run=0,maxRun=0;long prior=-1;
        foreach(long at in unknown){run=at-prior==EurStep?run+1:1;maxRun=Math.Max(run,maxRun);prior=at;}
        Dictionary<string,int> Coverage(Ucp1Episode x)
        {
            var counts=new Dictionary<string,int>(StringComparer.Ordinal);
            var clocks=streams[x.Symbol].Availability;
            for(long at=x.OpenAt;at<=x.CloseAt;at+=EurStep)
            {
                string reason=clocks.GetValueOrDefault(at,"UNOBSERVED_CLOCK");
                if(reason!="MONETARY_FRAME")counts[reason]=counts.GetValueOrDefault(reason)+1;
            }
            return counts;
        }
        return new {Base=DatedEurReport(policy,book,start,end,calibration),
            SampledUnknownEquityClocks=unknown.Length,LongestConsecutiveUnknownEquityClocks=maxRun,
            SampledUnknownEquityMinutes=unknown.Length*5,
            SampledFloatMinimumEur=curve.Where(x=>x.FundingCapital?.ConditionalEquityEur is not null)
                .Select(x=>x.FundingCapital!.ConditionalEquityEur-x.CashEur).DefaultIfEmpty(null).Min(),
            DaysWithClosed=trips.Select(x=>x.CloseAt/86_400_000L).Distinct().Count(),
            MaximumObservedHeldPendingEquityFraction=risk.Length==0?(decimal?)null:risk.Max(),
            ModeledClocksWithMarginOver70Percent=risk.Count(x=>x>.70m),
            CalibrationExcluded=used is null?null:trips.Where(x=>!used.Contains(x.PositionId)).Select(x=>new
            {
                x.PositionId,x.Symbol,x.Family,x.Side,x.OpenAt,x.CloseAt,x.Units,x.CrossedUnknownHistory,x.ExitReason,x.EntryRiskEur,
                MissingClocksByReason=Coverage(x),Context=x.EurContext,
                GrossEur=x.EconomicEvidence?.ClosedGrossEur??x.GrossEur,
                NetEur=reconciled.TryGetValue(x.PositionId,out var rec)?rec.Evidence.ClosedNetEur:null
            }).ToArray(),
            Episodes=trips.Select(x=>new {x.PositionId,x.Symbol,x.Family,x.Side,x.OpenAt,x.CloseAt,x.Units,x.CrossedUnknownHistory,
                GrossEur=x.EconomicEvidence?.ClosedGrossEur??x.GrossEur,
                ReconciledNetEur=reconciled.TryGetValue(x.PositionId,out var rec)?rec.Evidence.ClosedNetEur:null}).ToArray()};
    }

    public static int RunEer1(string inputPath,string reportPath,string calibrationFolder)
    {
        var raw=File.ReadAllBytes(inputPath);
        var input=JsonSerializer.Deserialize<EerInput>(raw,Json)??throw new ArgumentException("EER1_INPUT");
        long start=new DateTimeOffset(2026,10,26,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
        if(input.Start!=start||input.FitEnd!=start+14*86_400_000L||input.End!=start+28*86_400_000L||
            input.ProtocolSha256.Length!=64||input.EngineRevision.Length!=40||input.EvidenceManifestSha256.Length!=64||input.SourceAcquiredAt<input.End)
            throw new ArgumentException("EER1_PROTOCOL_BINDING");
        string manifest=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant();
        var source=new EerEvidence(input);
        var names=new[]{NativeUnifiedPortfolioEngine.EurFirst,NativeUnifiedPortfolioEngine.EurRank,
            NativeUnifiedPortfolioEngine.EurContextRank,NativeUnifiedPortfolioEngine.EurCash};
        var results=new List<object>();
        foreach(var stress in new[]{0m,.5m,1m})
        {
            string label=stress==0m?"S0":stress==.5m?"S1":"S2";
            string id=EerHash(input.ProtocolSha256+"|"+input.EngineRevision+"|"+manifest+"|"+label);
            var streams=input.Markets.Select(x=>new EerStream(x)).ToDictionary(x=>x.Source.Market.Name,StringComparer.Ordinal);
            var fit=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurFirst,fundingScenarioId:id);
            var books=names.ToDictionary(x=>x,x=>new NativeUnifiedPortfolioEngine(x,fundingScenarioId:id));
            NativeEurCalibration? calibration=null;
            int matchedFit=0,matchedComparison=0;
            for(long at=input.Start+EurOffset;at<input.End;at+=EurStep)
            {
                var frames=streams.Values.Select(x=>source.Frame(x,at,id,stress)).OfType<Ucp1MarketFrame>().ToArray();
                var frame=new Ucp1Frame(at,frames);
                if(at<input.FitEnd)
                {if(frames.Length>=2)matchedFit++;source.Advance(fit,frame,streams,id,stress);}
                else
                {
                    if(calibration is null)
                    {
                        calibration=NativeUnifiedPortfolioEngine.Restore(fit.Checkpoint()).ExportEurCalibration();
                        if(calibration.ObservationThrough>=at||calibration.Outcomes.Any(x=>x.AvailableAt>=at))throw new ArgumentException("EER1_FUTURE_CALIBRATION");
                        books[NativeUnifiedPortfolioEngine.EurRank].LoadEurCalibration(calibration);
                        books[NativeUnifiedPortfolioEngine.EurContextRank].LoadEurCalibration(calibration);
                    }
                    if(frames.Length>=2)matchedComparison++;
                    foreach(var b in books.Values)source.Advance(b,frame,streams,id,stress);
                }
                if((at-EurOffset-input.Start)%86_400_000L==0)
                    Console.WriteLine("EER1 "+label+" day "+((at-input.Start)/86_400_000L+1)+" / 28");
            }
            if(calibration is null)throw new ArgumentException("EER1_EMPTY_FIT");
            File.WriteAllText(Path.Combine(calibrationFolder,label+"-calibration.json"),JsonSerializer.Serialize(calibration,Json));
            var pooled=books[NativeUnifiedPortfolioEngine.EurRank].EurOpportunityReceipts;
            var contextual=books[NativeUnifiedPortfolioEngine.EurContextRank].EurOpportunityReceipts;
            static (long,string,string,int,decimal) Match(NativeEurOpportunity x)=>(x.At,x.Symbol,x.Family,x.Side,x.Units);
            var matches=pooled.Join(contextual,Match,Match,(a,b)=>(a,b)).ToArray();
            results.Add(new {Stress=label,SlippagePerSideSpreadMultiple=stress,CommissionAndDebitMultiple=1m+stress,ScenarioId=id,
                ContextTransfer=new {Matched=matches.Length,ComparablePayoffs=matches.Count(p=>p.a.Payoff is not null&&p.b.Payoff is not null),
                    ChangedNetBound=matches.Count(p=>p.a.Payoff?.NetLowerEur!=p.b.Payoff?.NetLowerEur),
                    ChangedDecision=matches.Count(p=>p.a.Decision!=p.b.Decision)},
                FitClocksWithAtLeastTwo=matchedFit,ComparisonClocksWithAtLeastTwo=matchedComparison,
                MarketEvidence=streams.Values.Select(x=>new {x.Source.Market.Name,x.Source.Market.OfficialAssetClass,x.Source.TermsAcquiredAt,x.Counts}).ToArray(),
                Fit=EerBook(NativeUnifiedPortfolioEngine.EurFirst,fit,input.Start,input.FitEnd,calibration,streams),
                Books=names.Select(n=>EerBook(n,books[n],input.FitEnd,input.End,null,streams)).ToArray(),
                CalibrationEpisodes=calibration.Outcomes.Length,
                CalibrationDays=calibration.Outcomes.Select(x=>x.ClosedAt/86_400_000L).Distinct().Count(),
                CalibrationCells=calibration.Outcomes.GroupBy(x=>new {x.Family,x.Side,Symbol=x.Context?.Symbol,Class=x.Context?.AssetClass})
                    .Select(g=>new {g.Key,Episodes=g.Count(),Days=g.Select(x=>x.ClosedAt/86_400_000L).Distinct().Count(),
                        GrossEur=g.Sum(x=>x.GrossEur),NetEur=g.Sum(x=>x.NetEur)}).ToArray()});
            File.WriteAllText(reportPath,JsonSerializer.Serialize(new {Purpose="EER1_EXTENDED_EXPOSED_CONDITIONAL_DEVELOPMENT",
                ManifestSha256=manifest,input.EvidenceManifestSha256,input.ProtocolSha256,input.EngineRevision,input.SourceAcquiredAt,input.Start,input.FitEnd,input.End,
                Results=results,BrokerNetCertified=false,IndependentConfirmation=false,ContinuousDrawdownCertified=false,
                Hard21Certified=false,Orders=0,CloudActivated=false},Json));
        }
        return 0;
    }
}
