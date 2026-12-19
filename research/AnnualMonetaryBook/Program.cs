using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

internal static partial class Program
{
    const long Hour=3600000,Day=86400000,Age=30000;
    const string Study="OWNER_ANNUAL_CONDITIONAL_MONETARY_PREFIX_1";
    static readonly JsonSerializerOptions J=new(){NumberHandling=JsonNumberHandling.AllowReadingFromString};
    record Manifest(string Study,long From,long Until,long DeclaredAt,string SourceSha256,string RegistrationSha256,string H1,string H1Sha256,string[] Symbols,long? SegmentFrom=null,string? Resume=null,string Ticks="ticks.bin",bool AllowAlternativeFx=false,string? CurrencyGraph=null,string? Policy=null,string ContextMode="LEGACY",bool ReconcileFundingCharges=false,string? FundingRecoveryFeed=null,string? FundingRecoveryFeedSha256=null,bool ExecutableManagementCompetition=false,bool DirectionalHeldAuthority=false,bool NativeCompleteCycleLearning=false,bool NativeAnnualJointOpening=false,bool AnnualContinuitySelection=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool SeparateQuoteGapGeometry=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool IndependentCycleObservation=false,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool AvailabilityAwareObservation=false,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] long? ObservationStart=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool HorizonAwareObservation=false,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool ObservationEqWitnessReadback=false,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool DecisionSymmetricContinuation=false);
    record Input(NativeSourceSeries[] Series);
    record Forecast(long At,long LatestTrainingAt,decimal Mean,decimal PositiveProbability);
    record Frozen(string Symbol,int H,string Target,long At,Forecast? Adaptive,long LatestFeedbackAt,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? SelectionSource=null);
    record Margin(decimal Units,decimal BuyMargin,decimal SellMargin);
    record Terms(NativeObservedContractTerms Contract,Margin[] Margin,bool ShortAllowed,int TradingMode,bool? AccountSwapFree,
        int? AccountType,int? MoneyDigits,int? PriceDigits,string Digest,string SourceRun);
    record Captured(string Symbol,long SourceProjectedAt,long SourceAcquiredAt,Terms Terms);
    record Coverage(string Symbol,string Side,long Day,long[][] Intervals);
    record Tick(long At,int Symbol,byte Side,long Value);
    sealed class Point {public long At=-1;public decimal? Value;}
    record Offer(string Symbol,int H,long At,long End,int Side,decimal Anchor,decimal Scale,decimal Mean,
        decimal Stop,decimal Target,decimal NetPerUnit,decimal RiskPerUnit,decimal UnitMargin,int MatureOrigins,int MatureDays,long LatestMaturity,MonetaryScenario[]? Distribution=null,NativeCompleteCycleSample[]? Cycles=null,long ForecastOrigin=0)
    {
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public decimal? ReserveStop {get;init;}
        [JsonIgnore] public decimal MonetaryRiskStop=>ReserveStop??Stop;
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public NativeCompleteCycleSample[]? PathCalibration {get;init;}
    }
    record Held(Offer Source,long FundingLast,decimal? InitialRiskEur=null,decimal? InitialUnits=null,long? InitialOrigin=null,long? OpenedAt=null)
    {
        // XIX-A diagnostics: the forecast geometry admitted at the confirmed fill.
        // Absent (null) for positions restored from older resumes; never inferred.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public decimal? EntryTarget {get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public long? EntryEnd {get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? EntryH {get;init;}
    }
    record Intent(string Id,Offer Source,long RequestedAt,decimal Units,bool Close,string Reason);
    record FundingGap(string PositionId,string Symbol,long FromExclusive,long ThroughInclusive,long ObservedAt,decimal Units,string Authority);
    record BookResume(string Schema,string Name,bool Complete,string LedgerSha256,Dictionary<string,Held> Held,
        Dictionary<string,Intent> Pending,long Sequence,int UnknownFunding,int UnknownEquity,int ObservedGuardViolations,
        int PartialFills,HashSet<string> CurrentlyUnknown,Dictionary<string,int> Rejects)
    {public Dictionary<string,FundingGap>? FundingGaps {get;init;}
        public Dictionary<string,Offer>? Reallocations {get;init;}
        public NativeCompleteCycleOutcome[]? OwnCycles {get;init;}
        public Dictionary<string,DeferredFundingCycle>? DeferredFundingCycles {get;init;}
        public FundingEvidence[]? FundingEvidence {get;init;}
        public FundingScheduleRecovery[]? FundingSchedules {get;init;}
        public Dictionary<string,ResolvedFundingWindow>? ResolvedFundingWindows {get;init;}}
    record MarketPoint(string Symbol,long BidAt,decimal? Bid,long AskAt,decimal? Ask);
    record MarketResume(string Schema,bool Complete,long From,long Until,long? LastReportedAt,Dictionary<string,decimal> Gap,MarketPoint[] Points);
    sealed partial class EnvironmentData
    {
        public readonly Manifest M;
        public readonly Dictionary<string,Captured> TermsBy;
        public readonly Dictionary<(string,int,long,string),Frozen> Forecasts;
        public readonly NativePartialPricePanel Panel;
        public readonly Dictionary<string,Point[]> Points;
        public readonly Dictionary<string,decimal> Gap=new();
        public readonly Dictionary<string,NativeQuoteGapEnvelope> ClassifiedGaps=new();
        public readonly List<NativeCompleteCycleOutcome> IndependentCycles=new();
        public readonly Dictionary<(string,string),long[][]> Cover;
        public readonly Dictionary<(string,int,long),(decimal Width,int Origins,int Days,long Latest)?> UncertaintyCache=new();
        readonly Dictionary<(string,int),Frozen[]> endpoints;
        public readonly Dictionary<(string Symbol,long At),long>? NativeMaturities;
        readonly Dictionary<(string Symbol,int H,long At),long>? ExtraHorizonMaturities;
        bool TryNativeMaturity(Frozen forecast,out long available)
        {
            if(forecast.H>1&&ExtraHorizonMaturities is not null)
                return ExtraHorizonMaturities.TryGetValue((forecast.Symbol,forecast.H,forecast.At),out available);
            return NativeMaturities!.TryGetValue((forecast.Symbol,forecast.At),out available);
        }
        public bool NativeComplementaryEconomicStudy=>NativeMaturities is not null;
        public EnvironmentData(string work,Frozen[]? newForecasts=null,Dictionary<(string Symbol,long At),long>? nativeMaturities=null,Dictionary<(string Symbol,int H,long At),long>? extraHorizonMaturities=null)
        {
            M=Read<Manifest>(Path.Combine(work,"manifest.json"));Check(M.Study==Study,"PREFIX_SCOPE");
            Check(!(M.SeparateQuoteGapGeometry||M.IndependentCycleObservation)||M.Resume is null&&RobustPolicy,"NEW_OBSERVATION_REQUIRES_FULL_WARMUP");
            TermsBy=Read<Captured[]>(Path.Combine(work,"terms.json")).ToDictionary(x=>x.Symbol);
            CurrencyGraph=M.CurrencyGraph is string graph?Read<CurrencyPair[]>(Path.Combine(work,graph)):Array.Empty<CurrencyPair>();
            Check((newForecasts is null)==(nativeMaturities is null),"NATIVE_COMPLEMENTARY_STUDY_SCOPE");
            NativeMaturities=nativeMaturities;ExtraHorizonMaturities=extraHorizonMaturities;
            if(NativeComplementaryEconomicStudy)M=M with{AllowAlternativeFx=true,ContextMode="UNCONDITIONAL"};
            if(M.NativeCompleteCycleLearning&&NativeComplementaryEconomicStudy)
            {
                Check(M.DirectionalHeldAuthority&&M.ExecutableManagementCompetition&&
                    M.Policy=="DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1","NATIVE_CYCLE_EXACT_SUCCESSOR_SCOPE");
                ReferenceCycles=Read<NativeCompleteCycleOutcome[]>(Path.Combine(work,"cycle-bank.json"));
                Check(ReferenceCycles.Length==541&&ReferenceCycles.All(x=>!x.CurrentPolicy&&x.MonetaryComplete&&
                    x.BookDomain==NativeResearchMonetaryScenario.Domain),"NATIVE_CYCLE_CONSERVED_REFERENCE_BANK");
            }
            Forecasts=(newForecasts??Read<Frozen[]>(Path.Combine(work,"frozen.json"))).ToDictionary(x=>(x.Symbol,x.H,x.At,x.Target));
            endpoints=Forecasts.Values.Where(x=>x.Target=="Endpoint"&&x.Adaptive is not null).GroupBy(x=>(x.Symbol,x.H)).ToDictionary(g=>g.Key,g=>g.ToArray());
            Panel=new(Read<Input>(Path.Combine(work,M.H1)).Series);
            Points=M.Symbols.ToDictionary(x=>x,x=>new[]{new Point(),new Point()});
            Cover=Read<Coverage[]>(Path.Combine(work,"coverage.json")).GroupBy(x=>(x.Symbol,x.Side))
                .ToDictionary(g=>g.Key,g=>RobustPolicy?UnionCoverage(g.SelectMany(x=>x.Intervals)):g.SelectMany(x=>x.Intervals).OrderBy(x=>x[0]).ToArray());
            LoadFundingRecoveryFeed(work);
            if(M.Resume is string resume)
            {
                var prior=Read<MarketResume>(Path.Combine(work,resume,"market-continuation.json"));
                Check(prior.Schema=="MXM_ANNUAL_MONETARY_MARKET_PREFIX_V1"&&prior.Complete&&prior.From==M.From&&prior.Until==M.SegmentFrom&&
                    prior.LastReportedAt==M.SegmentFrom-1&&prior.Points.Select(x=>x.Symbol).OrderBy(x=>x).SequenceEqual(M.Symbols.OrderBy(x=>x)),
                    "ANNUAL_CONTINUATION_MARKET_SCOPE");
                foreach(var p in prior.Points){Points[p.Symbol][0].At=p.BidAt;Points[p.Symbol][0].Value=p.Bid;
                    Points[p.Symbol][1].At=p.AskAt;Points[p.Symbol][1].Value=p.Ask;}
                foreach(var p in prior.Gap)Gap[p.Key]=p.Value;
            }
        }
        public NativeResearchMonetaryScenario Scenario(string symbol)=>new(M.RegistrationSha256,M.SourceSha256,M.DeclaredAt,M.From,M.Until,TermsBy[symbol].Terms.Contract);
        public void Update(Tick t)
        {
            InvalidateQuoteCaches();
            string s=M.Symbols[t.Symbol];var p=Points[s][t.Side];decimal? next=t.Value>0?t.Value/100000m:null;
            if(M.NativeAnnualJointOpening)AccumulateAnnualPeakSide(s,t.Side,p,next,t.At);
            bool freshCovered=false;
            if(p.Value is decimal previous&&next is decimal current)
            {
                Gap[s]=Math.Max(Gap.GetValueOrDefault(s),Math.Abs(current-previous));
                if(M.SeparateQuoteGapGeometry)
                {
                    freshCovered=t.At>p.At&&t.At-p.At<=Age&&CoveredPair(s,t.Side,p.At,t.At);
                    var g=ClassifiedGaps.GetValueOrDefault(s).Observe(previous,current,p.At,t.At,Age,freshCovered);
                    Check(g.AllObservedMaximum==Gap[s],"GAP_HISTORICAL_RESERVE_PARITY");ClassifiedGaps[s]=g;
                }
            }
            if(M.AvailabilityAwareObservation)RecordGapAuthority(t,p,next,freshCovered);
            p.At=t.At;p.Value=next;
        }
        bool CoveredPair(string symbol,int side,long from,long until)
        {
            if(!Cover.TryGetValue((symbol,side==0?"BID":"ASK"),out var intervals))return false;
            int lo=0,hi=intervals.Length-1;
            while(lo<=hi){int mid=lo+(hi-lo)/2;var x=intervals[mid];
                if(from<x[0])hi=mid-1;else if(from>x[1])lo=mid+1;else return until<=x[1];}
            return false;
        }
        public bool CoveredObservation(string symbol,long from,long until)
            =>Covered(symbol,0,from,until)&&Covered(symbol,1,from,until);
        public (decimal Trigger,decimal Reserve) StopGeometry(string symbol,decimal liquid,int side,decimal structural)
        {
            decimal original=liquid-side*(structural+2*Gap.GetValueOrDefault(symbol));
            if(!M.SeparateQuoteGapGeometry)return(original,original);
            var pair=ClassifiedGaps.GetValueOrDefault(symbol).Geometry(liquid,side,structural);
            Check(pair.Reserve==original&&side*(pair.Trigger-pair.Reserve)>=0m,"GEOMETRY_NO_RISK_RESERVE_REDUCTION");
            return pair;
        }
        bool Covered(string symbol,int side,long from,long until)
        {
            if(!Cover.TryGetValue((symbol,side==0?"BID":"ASK"),out var intervals))return false;
            long through=from-1;
            foreach(var r in intervals){if(r[1]<from)continue;if(r[0]>through+1)return false;through=Math.Max(through,r[1]);if(through>=until)return true;}
            return false;
        }
        public (decimal Bid,decimal Ask)? Direct(string symbol,long at)
        {
            if(!Points.TryGetValue(symbol,out var p)||p.Any(x=>x.Value is null||x.At>at||at-x.At>Age))return null;
            if(p[0].Value>p[1].Value||!Covered(symbol,0,p[0].At,at)||!Covered(symbol,1,p[1].At,at))return null;
            return(p[0].Value!.Value,p[1].Value!.Value);
        }
        public bool Later(string symbol,long requested)=>Points[symbol].All(p=>p.At>requested);
        public decimal? HeldTradeSideAt(string symbol,long at,int side)
        {
            if(side is not (1 or -1)||!Points.TryGetValue(symbol,out var p))return null;
            int k=side==1?0:1;var required=p[k];var other=p[1-k];
            return NativeFundingOperandAuthority.FreshTradeSide(at,Age,side,required.Value,required.At,
                required.At>=0&&required.At<=at&&Covered(symbol,k,required.At,at),other.Value,other.At);
        }
        // Only the closing execution side must be newly observed after a close
        // request. The ordinary full as-of Quote is STILL required by settlement.
        public bool LaterForClose(string symbol,long requested,long at,int side)
            =>HeldTradeSideAt(symbol,at,side).HasValue&&Points[symbol][side==1?0:1].At>requested;
        public NativeOriginalFxRate? Fx(string asset,long at)
        {
            if(asset=="EUR")return new(1,1,Array.Empty<string>());
            string inverse="EUR"+asset,forward=asset+"EUR";
            foreach(var (symbol,baseAsset,quoteAsset) in new[]{(inverse,"EUR",asset),(forward,asset,"EUR")})
                if(Direct(symbol,at) is {} p)
                    return NativeBrokerContractCosts.ComposeCausalQuoteToEur(asset,at,new[]{new NativeOriginalFxHop(symbol,baseAsset,quoteAsset,
                        Points[symbol].Min(x=>x.At),p.Bid,p.Ask,true)});
            if(M.AllowAlternativeFx)
            {
                var observations=CurrencyGraph.Select(c=>Direct(c.Symbol,at) is {} q?new NativeOriginalFxHop(c.Symbol,c.BaseAsset,c.QuoteAsset,
                    Points[c.Symbol].Min(x=>x.At),q.Bid,q.Ask,true):null).OfType<NativeOriginalFxHop>().ToArray();
                var route=NativeCurrentFxRoutes.ResolveOriginal(asset,at,observations);
                if(route is not null)return NativeBrokerContractCosts.ComposeCausalQuoteToEur(asset,at,route);
            }
            return null;
        }
        public LedgerQuote? Quote(string symbol,long at)=>DiagnoseQuote(symbol,at).Quote;
        public (decimal Width,int Origins,int Days,long Latest)? ResidualWidth(string symbol,int h,long at)
        {
            long cutoff=at/Day*Day;var key=(symbol,h,cutoff);
            if(UncertaintyCache.TryGetValue(key,out var cached))return cached;
            var cells=new List<(long Origin,long Mature,decimal Error)>();
            foreach(var f in endpoints.GetValueOrDefault((symbol,h),Array.Empty<Frozen>()).Where(x=>x.At+h*Hour<cutoff))
            {
                var state=Panel.State(symbol,f.At-15000,f.At);
                if(state is null||Panel.Label(state,h,f.At-15000+h*Hour).Endpoint is not decimal actual)continue;
                cells.Add((state.Origin,state.Origin+h*Hour,Math.Abs(actual-f.Adaptive!.Mean)));
            }
            int days=cells.Select(x=>x.Mature/Day).Distinct().Count();
            if(cells.Select(x=>x.Origin).Distinct().Count()<24||days<5){UncertaintyCache[key]=null;return null;}
            decimal width=cells.GroupBy(x=>x.Mature/Day).Average(g=>g.Select(x=>x.Error).OrderBy(x=>x).ElementAt((int)Math.Floor((g.Count()-1)*.9m)));
            var result=(width,cells.Count,days,cells.Max(x=>x.Mature));UncertaintyCache[key]=result;return result;
        }
        public Offer? LegacyBuild(string symbol,int h,long at,int? heldSide=null)
        {
            if(!TermsBy.TryGetValue(symbol,out var captured)||Quote(symbol,at) is not {} q||
                !Forecasts.TryGetValue((symbol,h,at,"Endpoint"),out var f)||f.Adaptive is not {} model||
                model.LatestTrainingAt>=at||f.LatestFeedbackAt>=at||at+h*Hour>=M.Until||
                !Forecasts.TryGetValue((symbol,h,at,"Favorable"),out var favorable)||favorable.Adaptive is null||
                !Forecasts.TryGetValue((symbol,h,at,"Adverse"),out var adverse)||adverse.Adaptive is null||
                Panel.State(symbol,at-15000,at) is not {} state||ResidualWidth(symbol,h,at) is not {} residual)return null;
            int side=heldSide??Math.Sign(model.Mean);if(side==0||side<0&&!captured.Terms.ShortAllowed)return null;
            decimal projectedBid=state.Anchor+state.Scale*model.Mean;
            decimal spread=q.Ask-q.Bid;
            if(projectedBid<=0)return null;
            var future=ProjectBid(q,projectedBid);
            var c=captured.Terms.Contract;decimal min=c.MinimumUnits;
            decimal expected=NativeExecutableEconomics.EstimateNet(q,future,side,min,
                NativeExecutableEconomics.EntryPrice(q,side,0),side>0?future.Bid:future.Ask,0);
            decimal? finance=ProjectedFinance(symbol,at,at+h*Hour,side,min,at,q);
            if(finance is null)return null;
            expected+=finance.Value;if(heldSide is null&&expected<=0)return null;
            decimal adverseSize=state.Scale*(Math.Max(0,side>0?adverse.Adaptive.Mean:favorable.Adaptive.Mean)+residual.Width);
            decimal liquid=side>0?q.Bid:q.Ask;
            decimal stop=liquid-side*(adverseSize+2*Gap.GetValueOrDefault(symbol));
            decimal target=side>0?future.Bid:future.Ask;
            if(stop<=0||heldSide is null&&side*(target-liquid)<=0)return null;
            decimal risk=-NativeExecutableEconomics.EstimateNet(q,q,side,min,NativeExecutableEconomics.EntryPrice(q,side,0),stop,0)-
                Math.Min(0,finance.Value);
            if(risk<=0)return null;
            return new(symbol,h,at,at+h*Hour,side,state.Anchor,state.Scale,model.Mean,stop,target,expected/min,risk/min,q.MarginPerUnit,
                residual.Origins,residual.Days,residual.Latest);
        }
        public decimal? ProjectedFinance(string symbol,long from,long through,int side,decimal units,long opened,LedgerQuote projection)
        {
            var c=TermsBy[symbol].Terms;
            return NativeBrokerContractCosts.DeclaredResearchProjectedSwapEur(Scenario(symbol),from,through,side,units,c.AccountSwapFree,
                c.AccountType,c.MoneyDigits,c.PriceDigits,t=>new(projection.Bid,Fx(c.Contract.QuoteAsset,projection.At)),opened);
        }
        public decimal? AccruedFinance(string symbol,long from,long through,int side,decimal units,long opened,LedgerQuote current)
        {
            if(RobustPolicy)return AccruedFinanceAsOf(symbol,from,through,side,units,opened);
            var c=TermsBy[symbol].Terms;
            return NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(Scenario(symbol),from,through,side,units,c.AccountSwapFree,
                c.AccountType,c.MoneyDigits,c.PriceDigits,charge=>charge==current.At
                    ?new NativeResearchRolloverObservation(charge,new(current.Bid,Fx(c.Contract.QuoteAsset,charge))):null,opened);
        }
    }
    sealed partial class Book
    {
        readonly string name;readonly EnvironmentData env;readonly string work,output;
        NativeFundedLedger ledger=new(Age);
        readonly Dictionary<string,Held> held=new();
        readonly Dictionary<string,Intent> pending=new();
        readonly RecordJournal<object> money,management,admissions;
        readonly List<object> monthly=new();
        readonly Dictionary<string,int> rejects=new();
        readonly Dictionary<string,FundingGap> fundingGaps=new();
        readonly HashSet<string> currentlyUnknown=new();
        readonly RecordJournal<LedgerEvent> facts;
        long sequence;long protectedSavedSequence=-1;bool nativeComplete;int unknownFunding,unknownEquity,observedGuardViolations,partialFills;
        readonly string? independentObservationSymbol;
        readonly bool jointResourceFrontier;
        bool IsIndependentObservation=>independentObservationSymbol is not null;
        public Book(string name,EnvironmentData env,string work,string output,string? independentObservationSymbol=null,bool jointResourceFrontier=false,bool continuousObservation=false)
        {
            this.name=name;this.env=env;this.work=work;this.output=output;
            this.independentObservationSymbol=independentObservationSymbol;
            this.jointResourceFrontier=jointResourceFrontier;
            Check(!jointResourceFrontier||env.RobustPolicy&&env.JointPolicy&&independentObservationSymbol is null,"ANNUAL_FRONTIER_EXPLICIT_RESEARCH_SCOPE");
            Check((!continuousObservation||IsIndependentObservation&&env.M.NativeAnnualJointOpening&&env.M.AnnualContinuitySelection)&&
                (!IsIndependentObservation||(env.M.IndependentCycleObservation||continuousObservation)&&env.JointPolicy&&env.M.Resume is null&&env.M.ReconcileFundingCharges),
                "INDEPENDENT_OBSERVATION_SCOPE");
            if(env.RobustPolicy)ledger=new NativeFundedLedger(Age,finalizeClockSampling:true,
                separateObservedPeakBoundFromMissingSamples:env.M.NativeAnnualJointOpening&&env.M.ReconcileFundingCharges,
                trackPeakRecovery:env.M.NativeAnnualJointOpening&&env.M.ReconcileFundingCharges);
            string spool=Path.Combine(work,"spool");Directory.CreateDirectory(spool);
            money=new(Path.Combine(spool,name+"-money.jsonl"),J);management=new(Path.Combine(spool,name+"-management.jsonl"),J);
            admissions=new(Path.Combine(spool,name+"-admissions.jsonl"),J);facts=new(Path.Combine(spool,name+"-facts.jsonl"),J);
            if(env.M.Resume is string resume)
            {
                string root=Path.Combine(work,resume);
                var prior=Read<BookResume>(Path.Combine(root,name+"-continuation.json"));
                using var checkpoint=File.OpenRead(Path.Combine(root,name+"-checkpoint.json"));
                Check(prior.Schema=="MXM_ANNUAL_MONETARY_CONTINUATION_V1"&&prior.Complete&&prior.Name==name&&
                    Convert.ToHexString(SHA256.HashData(checkpoint)).ToLowerInvariant()==prior.LedgerSha256,
                    "ANNUAL_CONTINUATION_LEDGER_BINDING");
                checkpoint.Position=0;ledger=NativeFundedLedger.RestoreCheckpoint(checkpoint);
                Check(ledger.PositionSnapshot().Select(x=>x.Id).OrderBy(x=>x).SequenceEqual(prior.Held.Keys.OrderBy(x=>x))&&
                    ledger.Summary().PendingIntents==prior.Pending.Count,"ANNUAL_CONTINUATION_EXPOSURE_ROSTER");
                Check(ledger.CheckpointClock==env.M.SegmentFrom-1&&
                    ledger.CheckpointPendingIds().OrderBy(x=>x).SequenceEqual(prior.Pending.Keys.OrderBy(x=>x)),
                    "ANNUAL_CONTINUATION_CLOCK_AND_PENDING_IDENTITIES");
                foreach(var p in prior.Held)held.Add(p.Key,p.Value);
                foreach(var p in prior.Pending)pending.Add(p.Key,p.Value);
                foreach(var p in prior.Rejects)rejects.Add(p.Key,p.Value);
                foreach(var p in prior.Reallocations??new Dictionary<string,Offer>())reallocations.Add(p.Key,p.Value);
                ownCycles.AddRange(prior.OwnCycles??Array.Empty<NativeCompleteCycleOutcome>());
                foreach(var row in prior.DeferredFundingCycles??new Dictionary<string,DeferredFundingCycle>())deferredFundingCycles.Add(row.Key,row.Value);
                if(env.M.ReconcileFundingCharges)
                {
                    foreach(var schedule in prior.FundingSchedules??Array.Empty<FundingScheduleRecovery>())
                        env.AcceptFundingSchedule(schedule,env.M.SegmentFrom!.Value-1);
                    env.RestoreFundingEvidence(prior.FundingEvidence??Array.Empty<FundingEvidence>(),env.M.SegmentFrom!.Value-1);
                    foreach(var w in prior.ResolvedFundingWindows??new Dictionary<string,ResolvedFundingWindow>())
                        resolvedFundingWindows.Add(w.Key,w.Value);
                }
                foreach(var p in prior.FundingGaps??new Dictionary<string,FundingGap>())fundingGaps.Add(p.Key,p.Value);
                foreach(var p in prior.CurrentlyUnknown)
                    if(ledger.PositionSnapshot().Any(x=>x.Symbol==p))currentlyUnknown.Add(p);
                sequence=prior.Sequence;unknownFunding=prior.UnknownFunding;unknownEquity=prior.UnknownEquity;
                observedGuardViolations=prior.ObservedGuardViolations;partialFills=prior.PartialFills;
                if(env.M.ReconcileFundingCharges)
                    Check(unknownFunding>=0&&unknownFunding==ledger.FundingChargeSnapshot().Sum(x=>x.UnknownWitnesses.Length)+fundingGaps.Count+resolvedFundingWindows.Count,
                        "RESTORED_FUNDING_HISTORY_MUST_HAVE_RECONSTRUCTED_CHARGES_OR_PRESERVED_GAPS");
            }
        }
        NativeFundedLedger RestoreStreamedLedger()
        {
            string temporary=Path.Combine(work,"spool",name+"-restore-"+Guid.NewGuid().ToString("N")+".tmp");
            using var checkpoint=new FileStream(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,
                65536,FileOptions.DeleteOnClose);
            ledger.WriteCheckpoint(checkpoint);checkpoint.Position=0;
            return NativeFundedLedger.RestoreCheckpoint(checkpoint);
        }
        public void MonthlyRestore(long at)
        {
            var before=ledger.Summary(at);
            var restored=RestoreStreamedLedger();
            Check(before==restored.Summary(at),"ANNUAL_MONETARY_MONTHLY_LEDGER_PARITY");
            string state=JsonSerializer.Serialize(new{Held=held,Pending=pending,Unknown=currentlyUnknown,FundingGaps=fundingGaps,Reallocations=reallocations,OwnCycles=ownCycles,DeferredFundingCycles=deferredFundingCycles,ResolvedFundingWindows=resolvedFundingWindows},J);
            using var doc=JsonDocument.Parse(state);
            var heldAgain=doc.RootElement.GetProperty("Held").Deserialize<Dictionary<string,Held>>(J)!;
            var pendingAgain=doc.RootElement.GetProperty("Pending").Deserialize<Dictionary<string,Intent>>(J)!;
            var unknownAgain=doc.RootElement.GetProperty("Unknown").Deserialize<HashSet<string>>(J)!;
            var fundingAgain=doc.RootElement.GetProperty("FundingGaps").Deserialize<Dictionary<string,FundingGap>>(J)!;
            Check(JsonSerializer.Serialize(heldAgain,J)==JsonSerializer.Serialize(held,J)&&
                JsonSerializer.Serialize(pendingAgain,J)==JsonSerializer.Serialize(pending,J)&&unknownAgain.SetEquals(currentlyUnknown)&&
                JsonSerializer.Serialize(fundingAgain,J)==JsonSerializer.Serialize(fundingGaps,J),
                "ANNUAL_MONETARY_MONTHLY_STRATEGY_PARITY");
            var reallocationsAgain=doc.RootElement.GetProperty("Reallocations").Deserialize<Dictionary<string,Offer>>(J)!;
            var cyclesAgain=doc.RootElement.GetProperty("OwnCycles").Deserialize<NativeCompleteCycleOutcome[]>(J)!;
            var deferredAgain=doc.RootElement.GetProperty("DeferredFundingCycles").Deserialize<Dictionary<string,DeferredFundingCycle>>(J)!;
            Check(JsonSerializer.Serialize(deferredAgain,J)==JsonSerializer.Serialize(deferredFundingCycles,J),"DEFERRED_CYCLE_FUNDING_RESTORE");
            Check(JsonSerializer.Serialize(doc.RootElement.GetProperty("ResolvedFundingWindows").Deserialize<Dictionary<string,ResolvedFundingWindow>>(J),J)==
                JsonSerializer.Serialize(resolvedFundingWindows,J),"RESOLVED_FUNDING_WINDOW_HISTORY_RESTORE");
            Check(JsonSerializer.Serialize(reallocationsAgain,J)==JsonSerializer.Serialize(reallocations,J)&&
                JsonSerializer.Serialize(cyclesAgain,J)==JsonSerializer.Serialize(ownCycles,J),"JOINT_LEARNING_AND_REALLOCATION_RESTORE");
            ledger=restored;held.Clear();pending.Clear();currentlyUnknown.Clear();fundingGaps.Clear();reallocations.Clear();ownCycles.Clear();deferredFundingCycles.Clear();
            foreach(var p in heldAgain)held.Add(p.Key,p.Value);
            foreach(var p in pendingAgain)pending.Add(p.Key,p.Value);
            foreach(var p in unknownAgain)currentlyUnknown.Add(p);
            foreach(var p in fundingAgain)fundingGaps.Add(p.Key,p.Value);
            foreach(var p in reallocationsAgain)reallocations.Add(p.Key,p.Value);ownCycles.AddRange(cyclesAgain);
            foreach(var p in deferredAgain)deferredFundingCycles.Add(p.Key,p.Value);
            monthly.Add(new{At=at,before.CashEur,before.LiquidationEquityEur,before.ObservedPeakEur,before.MaximumSampledDrawdown,
                before.OpenPositions,before.PendingIntents,before.CompleteRoundTrips,before.EventChainHash,
                LedgerRestored=true,StrategyRestored=true,CapitalReset=false,PeakReset=false});
        }
        bool CurrentFundingKnown=>fundingGaps.Count==0&&ledger.FundingChargeAuthorityKnown;
        bool FundingAllowsOpen=>(env.M.ReconcileFundingCharges||unknownFunding==0)&&CurrentFundingKnown;
        void Reject(string reason){rejects[reason]=rejects.GetValueOrDefault(reason)+1;}
        LedgerQuote[] Quotes(long at)=>env.M.Symbols.Select(s=>env.Quote(s,at)).OfType<LedgerQuote>().ToArray();
        void Event(long at,string kind,string id="",string symbol="",int side=0,decimal units=0,decimal price=0,
            decimal fee=0,decimal margin=0,string reason="",decimal financing=0,long? chargeAt=null,string? fundingTerms=null,string? sourceEvidence=null)
        {
            BeforeEconomicEvent(at);
            var before=ledger.Summary(at);var e=new LedgerEvent(name+"-"+(++sequence),at,kind,id,symbol,side,units,price,fee,margin,0,
                at,chargeAt??at,kind.StartsWith("REQUEST")||kind is "MODEL_GLOBAL_PROTECTION_SUPERSEDE" or "MODEL_NATIVE_STOP_TRIGGER" or NativeProtectiveIntentPriority.AuthorityKind?1:0,reason,sourceEvidence??env.M.RegistrationSha256,kind is "MODEL_OPEN_INTENT_EXPIRED" or "MODEL_GLOBAL_PROTECTION_SUPERSEDE" or "MODEL_NATIVE_STOP_TRIGGER" or NativeProtectiveIntentPriority.AuthorityKind?Array.Empty<LedgerQuote>():Quotes(at),financing)
                {FundingChargeAt=chargeAt,FundingTermsSha256=fundingTerms,TracksLateFunding=env.M.ReconcileFundingCharges&&kind=="REQUEST_OPEN",UnavailableQuoteSymbols=kind is "MODEL_OPEN_INTENT_EXPIRED" or "MODEL_GLOBAL_PROTECTION_SUPERSEDE" or "MODEL_NATIVE_STOP_TRIGGER" or NativeProtectiveIntentPriority.AuthorityKind?null:env.M.Symbols.Where(s=>env.Quote(s,at) is null).ToArray()};
            ledger.Apply(e);facts.Add(e);var after=ledger.Summary(at);
            if(env.M.NativeAnnualJointOpening)CaptureAnnualRecoveryPoint(at,after);
            var nativeValuations=env.RobustPolicy?ledger.InspectConditionalPositions(at,Array.Empty<LedgerQuote>()).ToDictionary(x=>x.PositionId):null;
            var operands=ledger.PositionSnapshot().Select(p=>
            {
                var q=nativeValuations is null?env.Quote(p.Symbol,at):nativeValuations[p.Id].Mark;
                decimal? value=nativeValuations is not null?nativeValuations[p.Id].FloatingAfterExitCostsEur:
                    q is null||p.EntryPrice is null?null:NativeExecutableEconomics.LiquidationIncremental(q,p.Side,p.Units,p.EntryPrice.Value);
                return new {p.Id,p.Symbol,p.Units,FloatingLiquidationEur=value};
            }).ToArray();
            money.Add(new{At=at,Kind=kind,Id=id,Symbol=symbol,Units=units,CashBefore=before.CashEur,CashDelta=after.CashEur-before.CashEur,
                CashAfter=after.CashEur,Equity=after.LiquidationEquityEur,UsedMargin=after.UsedMarginEur,HeldOperands=operands,
                FeeEur=fee,FinancingEur=financing,Peak=after.ObservedPeakEur,SampledDrawdown=after.MaximumSampledDrawdown,
                Held=after.OpenPositions,Pending=after.PendingIntents,after.EventChainHash,
                FundingAuthorityKnown=CurrentFundingKnown,FundingAdjustedEquityEur=CurrentFundingKnown?after.LiquidationEquityEur:null});
        }
        bool OpeningSymbolAvailable(string symbol)=>!ledger.PositionSnapshot().Any(x=>x.Symbol==symbol)&&
            !pending.Values.Any(x=>x.Source.Symbol==symbol);
        bool ExecutableManagementCompetition=>env.JointPolicy||env.M.ExecutableManagementCompetition;
        decimal PendingMargin()=>pending.Values.Where(x=>!x.Close).Sum(x=>x.Units*x.Source.UnitMargin);
        decimal ReservedRisk()=>held.Where(x=>ledger.PositionSnapshot().Any(p=>p.Id==x.Key))
            .Sum(x=>ledger.PositionSnapshot().First(p=>p.Id==x.Key).Units*x.Value.Source.RiskPerUnit)+
            pending.Values.Where(x=>!x.Close).Sum(x=>x.Units*x.Source.RiskPerUnit);
        decimal Units(Offer offer,LedgerSummary summary)
        {
            if(summary.LiquidationEquityEur is not decimal equity||summary.FreeMarginEur is not decimal free||RiskPeak(summary) is not decimal peak)return 0;
            if(env.RobustPolicy)return RobustUnits(offer,summary);
            var c=env.TermsBy[offer.Symbol].Terms.Contract;
            decimal budget=Math.Min(equity*.10m,.299m*peak-(peak-equity)-ReservedRisk());
            decimal max=Math.Min(c.MaximumUnits,Math.Min(budget/offer.RiskPerUnit,.70m*(free-PendingMargin())/offer.UnitMargin));
            if(max<c.MinimumUnits)return 0;
            return c.MinimumUnits+Math.Floor((max-c.MinimumUnits)/c.VolumeStepUnits)*c.VolumeStepUnits;
        }
        static object? PublicOffer(Offer? o)=>o is null?null:new{o.Symbol,o.H,o.At,o.End,o.Side,o.NetPerUnit,o.RiskPerUnit,o.UnitMargin,o.MatureOrigins,o.MatureDays,o.LatestMaturity};
        // One hourly management step for one held position (extracted from Clock
        // without behaviour change so the witnesses exercise the same code).
        void ManageHeldPosition(long at,LedgerPosition p,Held h,Offer? next,Offer[] offers)
        {
            // XIX-A symmetric policy (MAI-3 B3): the entry horizon is enforced on
            // EVERY path. A successor forecast does not extend it.
            if(DecisionSymmetric&&at>=(h.EntryEnd??h.Source.End))
            {
                RecordEntryHorizonClose(at,p,h,next);
                Close(at,p,p.Units,"FORECAST_AUTHORITY_ENDED_WITHOUT_SUCCESSOR",next);
                return;
            }
            if(ExecutableManagementCompetition&&ManagementEnabled&&env.Quote(p.Symbol,at) is {} jointQuote)
                ManageJointCapital(at,p,next,offers,jointQuote);
            else if(ManagementEnabled&&env.Quote(p.Symbol,at) is {} q)
            {
                Offer? alternative=FundingAllowsOpen?offers.FirstOrDefault(x=>x.Symbol!=p.Symbol&&OpeningSymbolAvailable(x.Symbol)):null;
                decimal? remaining=null;
                lastRobustContinuation=null;
                lastRobustTailScenarios=null;
                if(next is not null)
                {
                    decimal mid=next.Anchor+next.Scale*next.Mean,spread=q.Ask-q.Bid;
                    var expected=ProjectBid(q,mid);
                    decimal? futureFunding=env.ProjectedFinance(p.Symbol,at,next.End,p.Side,p.Units,p.EntryAt,q);
                    if(env.RobustPolicy)remaining=RobustRemaining(DecisionSymmetric?ContinuationGeometry(h,p,next):next,q,p,at);
                    else if(futureFunding is not null)remaining=NativeExecutableEconomics.LiquidationIncremental(expected,p.Side,p.Units,p.EntryPrice!.Value)
                        +futureFunding.Value-NativeExecutableEconomics.LiquidationIncremental(q,p.Side,p.Units,p.EntryPrice.Value);
                }
                var now=ledger.Summary(at);
                // Legacy: remaining is the lower bound (robust) or the point
                // estimate and the position closes at <=0. The opt-in
                // decision-symmetric rule (robust distribution only) closes
                // only on a proven negative expectation (upper bound < 0) and
                // compares alternatives against the hold upper bound.
                var continuation=env.RobustPolicy&&next is not null&&remaining is not null?lastRobustContinuation:null;
                var tailOperands=SymmetricTailOperands(at,continuation is null?null:lastRobustTailScenarios);
                bool economicClose=remaining is decimal remainingBound&&(continuation is {} cu?
                    NativeContinuationDecision.EconomicCloseRequired(cu,DecisionSymmetric,tailOperands.Tail,tailOperands.Budget,DecisionSymmetric,tailOperands.Material):remainingBound<=0m);
                decimal? holdComparison=continuation is {} cc?NativeContinuationDecision.HoldComparisonValueEur(cc,DecisionSymmetric,
                    tailOperands.Tail,tailOperands.Budget,DecisionSymmetric,tailOperands.Material):remaining;
                RecordContinuationDiagnostic(at,p,next,next is not null&&DecisionSymmetric?ContinuationGeometry(h,p,next):next,q,continuation,"SINGLE_POSITION",
                    next is null||remaining is null?"CLOSE_REMAINING_DISTRIBUTION_OR_FINANCING_UNAVAILABLE":
                    economicClose?"CLOSE_ECONOMIC_CONTINUATION":"HOLD_OR_COMPARE_ALTERNATIVE",remaining);
                if(next is null||remaining is null)Close(at,p,p.Units,"REMAINING_DISTRIBUTION_OR_FINANCING_UNAVAILABLE",next,alternative);
                else if(economicClose)Close(at,p,p.Units,"ECONOMIC_CONTINUATION",next,alternative);
                else if(next is not null&&holdComparison is decimal remainingValue&&alternative is not null&&now.FreeMarginEur is decimal free&&
                    ProductivityExceeds(()=>alternative.NetPerUnit/alternative.UnitMargin/alternative.H,()=>remainingValue/(p.Units*q.MarginPerUnit*next.H)))
                {
                    var ac=env.TermsBy[alternative.Symbol].Terms.Contract;var pc=env.TermsBy[p.Symbol].Terms.Contract;
                    decimal marginNeed=Math.Max(0,ac.MinimumUnits*alternative.UnitMargin-(free-PendingMargin())*.70m);
                    decimal riskAvailable=now.LiquidationEquityEur is decimal equity&&RiskPeak(now) is decimal riskPeak?
                        .299m*riskPeak-(riskPeak-equity)-ReservedRisk():0m;
                    decimal riskNeed=Math.Max(0,ac.MinimumUnits*alternative.RiskPerUnit-riskAvailable);
                    decimal required=Math.Max(marginNeed/q.MarginPerUnit,riskNeed/h.Source.RiskPerUnit);
                    decimal release=required>0?Math.Ceiling(required/pc.VolumeStepUnits)*pc.VolumeStepUnits:0;
                    if(release>=pc.MinimumUnits&&p.Units-release>=pc.MinimumUnits)
                        Close(at,p,release,"ALTERNATIVE_CAPITAL_PRODUCTIVITY",next,alternative);
                    else if(env.RobustPolicy&&required>0&&alternative.NetPerUnit*ac.MinimumUnits>remainingValue&&
                        UnitsAfterFullClose(alternative,p,now)>0)
                        Close(at,p,p.Units,"ECONOMIC_CONTINUATION",next,alternative);
                }
                management.Add(new{At=at,p.Id,p.Symbol,Action=pending.ContainsKey(p.Id)?"REQUESTED":"HOLD",
                    RemainingAdvantageEur=remaining,AlternativeProductivity=alternative?.NetPerUnit/alternative?.UnitMargin,
                    AlternativeAuthority=alternative is null?"NO_ELIGIBLE_COMPETING_OFFER_AT_THIS_CLOCK":"DECLARED_CURRENT_TERMS_MODEL",
                    CapitalReleasedAtRequest=0m});
            }
            if(next is not null&&!pending.ContainsKey(p.Id))held[p.Id]=RollHeld(held[p.Id],h.Source,p,next);
            else if(at>=h.Source.End&&!pending.ContainsKey(p.Id))Close(at,p,p.Units,"FORECAST_AUTHORITY_ENDED_WITHOUT_SUCCESSOR");
        }
        void Close(long at,LedgerPosition p,decimal units,string reason,Offer? successor=null,Offer? competitor=null)
        {
            if(pending.ContainsKey(p.Id))
            {
                TryProtectiveSupersession(at,p,reason);
                return;
            }
            bool partial=units<p.Units;
            if(partial)
            {
                try{var c=env.TermsBy[p.Symbol].Terms.Contract;NativeBrokerContractCosts.Validate(c,units);NativeBrokerContractCosts.Validate(c,p.Units-units);}
                catch(ArgumentException){Reject("ILLEGAL_PARTIAL_CONTRACT_VOLUME");return;}
            }
            string nativeReason=partial?NativeRemainingReductionExecution.Reason:
                reason=="ECONOMIC_CONTINUATION"?NativeRemainingCloseExecution.Reason:reason;
            Event(at,"REQUEST_CLOSE",p.Id,p.Symbol,p.Side,units,reason:nativeReason);
            pending[p.Id]=new(p.Id,held[p.Id].Source,at,units,true,nativeReason);
            management.Add(new{At=at,p.Id,p.Symbol,p.Units,RequestedUnits=units,Action=partial?"REDUCE":"CLOSE",Reason=reason,
                RemainingSource=PublicOffer(successor),CompetingSource=PublicOffer(competitor),CapitalReleasedAtRequest=0m,
                EntryFeesAlreadyBooked=p.EntryFeeRemaining,BookedFinancing=p.FinancingRemaining});
        }
        // An untransmitted opening intent cannot outlive its frozen forecast
        // authority. A missing quote cannot keep its reservation indefinitely.
        // This is NOT a held-position time exit or a broker cancellation.
        void ExpireOpeningAuthority(long at)
        {
            foreach(var intent in pending.Values.Where(x=>!x.Close&&at>=x.Source.End&&at>x.RequestedAt).ToArray())
                ExpireOpening(at,intent,"FORECAST_AUTHORITY_ENDED_WITHOUT_FILL",true);
        }
        void ExpireOpening(long at,Intent intent,string gate,bool elapsed=false)
        {
            Check(!intent.Close&&pending.ContainsKey(intent.Id)&&at>intent.RequestedAt,
                "ANNUAL_LOCAL_OPEN_EXPIRY_IDENTITY");
            Event(at,"MODEL_OPEN_INTENT_EXPIRED",intent.Id,intent.Source.Symbol,intent.Source.Side,intent.Units,
                reason:elapsed?"MODEL_UNTRANSMITTED_OPEN_RESPONSE_WINDOW_EXPIRED":"MODEL_UNTRANSMITTED_OPEN_FUNDED_FILL_REJECTED");
            pending.Remove(intent.Id);
            TrackContinuousExpiry(at,intent,gate);
            admissions.Add(new{At=at,intent.Id,intent.Source.Symbol,intent.Source.Side,intent.Source.H,intent.Units,
                Decision="OPEN_INTENT_TERMINAL_REFUSAL",RequestedAt=intent.RequestedAt,
                ForecastOrigin=intent.Source.ForecastOrigin,AuthorityEnd=intent.Source.End,Gate=gate,
                ReservationReleasedOnly=true,RealBrokerCancellation=false});
            Reject(elapsed?"OPEN_FORECAST_AUTHORITY_EXPIRED":gate);
        }
        public void Clock(long at)
        {
            if(env.RobustPolicy||env.M.ReconcileFundingCharges)env.ObserveFundingAt(at);
            Event(at,"MARK");
            ExpireOpeningAuthority(at);
            var summary=ledger.Summary(at);
            if(summary.LiquidationEquityEur is null){unknownEquity++;RecordObserverUnknownEquity(at,"CLOCK");Reject("CURRENT_LIQUIDATION_UNKNOWN");}
            if(summary.MaximumSampledDrawdown>=.30m)observedGuardViolations++;
            if(env.M.ReconcileFundingCharges)ProcessContractualFunding(at);
            else foreach(var position in ledger.PositionSnapshot())
            {
                var h=held[position.Id];var q=env.Quote(position.Symbol,at);
                decimal? funding=q is null?
                    env.AccruedFinanceAtClock(position.Symbol,h.FundingLast,at,position.Side,position.Units,position.EntryAt):
                    env.AccruedFinance(position.Symbol,h.FundingLast,at,position.Side,position.Units,position.EntryAt,q);
                if(funding is null)
                {
                    unknownFunding++;Reject("UNSETTLED_FINANCING");
                    fundingGaps[position.Id+":"+at]=new(position.Id,position.Symbol,h.FundingLast,at,at,position.Units,
                        "CHARGE_CLOCK_MONETARY_OBSERVATION_UNAVAILABLE_NOT_ZERO_NOT_ADDITIVE");
                    Close(at,position,position.Units,"UNRESOLVED_MONETARY_AUTHORITY");
                }
                else
                {
                    if(funding!=0)Event(at,"FINANCING",position.Id,position.Symbol,position.Side,position.Units,
                        reason:"DECLARED_CURRENT_TERMS_MODEL_REPLAY",financing:funding.Value);
                    held[position.Id]=h with{FundingLast=at};
                }
            }
            summary=ledger.Summary(at);
            decimal? guardedPeak=RiskPeak(summary);
            RecordResidualStress(at,summary,guardedPeak);
            if((summary.LiquidationEquityEur is decimal guarded&&guardedPeak is decimal peak&&
                (summary.MaximumSampledDrawdown>=.30m||peak-guarded+ReservedRisk()>=.30m*peak))||
                env.M.NativeAnnualJointOpening&&guardedPeak is null)
                foreach(var p in ledger.PositionSnapshot())Close(at,p,p.Units,"PROJECTED_GLOBAL_HELD_PENDING_PROTECTION");
            if(at%Hour!=15000)return;
            var offers=env.M.Symbols.Where(s=>!IsIndependentObservation||s==independentObservationSymbol).SelectMany(s=>new[]{1,2}.SelectMany(h=>env.JointPolicy&&name!="MIN_PROXY_PRIOR"?env.BuildAll(s,h,at):
                new[]{env.Build(s,h,at)}.OfType<Offer>()))
                .OrderByDescending(x=>x.NetPerUnit/x.UnitMargin/x.H).ThenBy(x=>x.Symbol,StringComparer.Ordinal).ThenBy(x=>x.H).ToArray();
            foreach(var p in ledger.PositionSnapshot())
            {
                if(pending.ContainsKey(p.Id))continue;
                var h=held[p.Id];var next=ManagementEnabled?env.Build(p.Symbol,h.Source.H,at,p.Side):
                    offers.FirstOrDefault(x=>x.Symbol==p.Symbol&&x.Side==p.Side);
                ManageHeldPosition(at,p,h,next,offers);
            }
            if(IsIndependentObservation)return; // Only the separate scheduled observer may initiate an episode.
            if(env.M.NativeAnnualJointOpening)RecordAnnualDecisionAuthority(at,offers.Length);
            if(!FundingAllowsOpen||summary.LiquidationEquityEur is null||summary.MaximumSampledDrawdown>=.30m)return;
            // The new annual study uses the existing actual-volume joint
            // allocator on the same native directional roster. No change to
            // fill, funding, risk, or management protection gates.
            if((env.JointPolicy||env.M.NativeAnnualJointOpening)&&name!="MIN_PROXY_PRIOR"){AllocateJoint(at,offers);return;}
            foreach(var rawOffer in offers)
            {
                var offer=rawOffer;
                if(!OpeningSymbolAvailable(offer.Symbol))continue;
                // Keep #1186's opening roster/order and risk gates. The new
                // learning consumer changes the actual distribution used at
                // legal volume and carries that same issued sample to fill.
                if(env.M.NativeCompleteCycleLearning)offer=WithCompleteCycles(offer,at);
                var now=ledger.Summary(at);var exact=env.JointPolicy?JointChoice(offer,now,at):null;
                decimal units=env.JointPolicy?exact?.Units??0m:Units(offer,now);
                if(exact is not null)offer=exact.Offer with{RiskPerUnit=exact.RiskEur/exact.Units};
                admissions.Add(new{offer.Symbol,offer.H,At=at,Units=units,offer.NetPerUnit,offer.RiskPerUnit,offer.UnitMargin,
                    offer.MatureOrigins,offer.MatureDays,offer.LatestMaturity,
                    DistributionAuthority=offer.Cycles is null?"ENDPOINT_RESIDUAL":"MATURE_COMPLETE_CYCLE",
                    Decision=units>0?"REQUEST_OPEN":"WAIT_COMMON_CAPITAL"});
                if(units<=0){Reject("COMMON_CAPITAL_OR_PROJECTED_RISK");continue;}
                string id=name+"-P"+(++sequence);
                Event(at,"REQUEST_OPEN",id,offer.Symbol,offer.Side,units,reason:"NATIVE_CONDITIONAL_SELECTION");
                TrackContinuousConsumption(at,id,offer,"REQUEST");
                pending[id]=new(id,offer,at,units,false,"NATIVE_CONDITIONAL_SELECTION");
            }
        }
        void RecordHeldSourceAuthority(long at,LedgerPosition p,decimal? tradeSide,bool stopReached)
        {
            var a=env.DiagnoseQuote(p.Symbol,at);
            string oppositeStale=p.Side==1?"DIRECT_ASK_STALE":"DIRECT_BID_STALE";
            NativeSingleSideLiquidation? value=null;
            long? sideAt=tradeSide.HasValue?env.Points[p.Symbol][p.Side==1?0:1].At:null;
            if(tradeSide is decimal price&&sideAt is long observed&&p.EntryPrice is decimal entry&&
                a.Direct.Causes.SequenceEqual(new[]{oppositeStale})&&
                env.TermsBy.TryGetValue(p.Symbol,out var captured)&&
                captured.SourceAcquiredAt==captured.Terms.Contract.ObservedAtUtcMs&&
                env.Fx(captured.Terms.Contract.QuoteAsset,at) is {} fx)
            {
                var c=captured.Terms.Contract;var usd=env.Fx("USD",at);
                var minimum=c.MinimumCommissionAsset is string asset?env.Fx(asset,at):null;
                try{value=NativeBrokerContractCosts.DeclaredResearchSingleSideLiquidation(env.Scenario(p.Symbol),
                    at,observed,p.Side,p.Units,entry,price,p.SlippagePerSide,fx,usd?.DebitToEur??0m,minimum?.DebitToEur);}
                catch(ArgumentException){}
            }
            management.Add(new{At=at,p.Id,p.Symbol,p.Side,p.Units,Decision="HELD_OPERATION_SPECIFIC_SOURCE_AUTHORITY",
                RequiredSide=p.Side==1?"BID":"ASK",RequiredSideKnown=tradeSide.HasValue,ObservedSideAt=sideAt,
                OppositeStale=a.Direct.Causes.Contains(oppositeStale),DirectCauses=a.Direct.Causes,CompositeCauses=a.Causes,
                StopObserved=stopReached,ConditionalFloatingEur=value?.FloatingAfterExitCostsEur,
                ConditionalExitFeeEur=value?.ExitFeeEur,CapitalReleasedAtRequest=0m,
                FullEquityCertified=false,FillCertified=false,AdmissionAuthority=false});
        }
        public void Tick(long at)
        {
            ExpireOpeningAuthority(at);
            if(env.M.ReconcileFundingCharges){env.ObserveFundingAt(at);ProcessContractualFunding(at);}
            foreach(var p in ledger.PositionSnapshot())
            {
                var direct=env.RobustPolicy?env.Direct(p.Symbol,at):null;
                decimal? tradeSide=direct is {} pair?(p.Side>0?pair.Bid:pair.Ask):
                    env.M.DirectionalHeldAuthority?env.HeldTradeSideAt(p.Symbol,at,p.Side):null;
                bool stopReached=env.RobustPolicy&&tradeSide is decimal observed&&
                    NativeExecutableEconomics.TradeStopReached(p.Side,observed,held[p.Id].Source.Stop);
                if(stopReached)TryProtectiveSupersession(at,p,"OBSERVED_TRADE_SIDE_STOP_TRIGGER");
                bool known=env.Quote(p.Symbol,at) is not null;
                if(!known&&currentlyUnknown.Add(p.Symbol))
                {
                    Event(at,"MARK");unknownEquity++;RecordObserverUnknownEquity(at,"TICK");
                    if(env.M.DirectionalHeldAuthority)
                    {
                        RecordHeldSourceAuthority(at,p,tradeSide,stopReached);
                        RecordSourceUnknownDiagnostic(at,p,stopReached);
                        // A witnessed stop must not be hidden by a missing opposite
                        // side or monetary route. All other unknown composite
                        // authorities retain the existing protective response.
                        Close(at,p,p.Units,stopReached?"OBSERVED_TRADE_SIDE_STOP_TRIGGER":"CURRENT_MONETARY_SOURCE_UNKNOWN");
                    }
                    else{RecordSourceUnknownDiagnostic(at,p,stopReached);Close(at,p,p.Units,"CURRENT_MONETARY_SOURCE_UNKNOWN");}
                }
                else if(known&&currentlyUnknown.Remove(p.Symbol))Event(at,"MARK");
            }
            TryReconstructAnnualPeak(at);
            foreach(var intent in pending.Values.ToArray())
            {
                var closingPosition=env.M.DirectionalHeldAuthority&&intent.Close?
                    ledger.PositionSnapshot().Single(p=>p.Id==intent.Id):null;
                bool later=closingPosition is {} position?
                    env.LaterForClose(position.Symbol,intent.RequestedAt,at,position.Side):
                    env.Later(intent.Source.Symbol,intent.RequestedAt);
                if(at<=intent.RequestedAt||!later||env.Quote(intent.Source.Symbol,at) is not {} q)continue;
                if(intent.Close)
                {
                    var p=ledger.PositionSnapshot().First(x=>x.Id==intent.Id);
                    Event(at,"CLOSE_FILL",p.Id,p.Symbol,p.Side,intent.Units,p.Side>0?q.Bid:q.Ask,NativeFundedLedger.Fee(q,intent.Units,-p.Side),
                        reason:intent.Reason);
                    pending.Remove(p.Id);
                    if(intent.Units==p.Units){RememberCompleteCycle(p,at);held.Remove(p.Id);currentlyUnknown.Remove(p.Symbol);}else partialFills++;
                    TryReconstructAnnualPeak(at);
                    if(ExecutableManagementCompetition)RevalidateReleasedOpportunity(p.Id,intent.Reason,at);
                }
                else
                {
                    if(!FundingAllowsOpen)
                    {
                        if(env.RobustPolicy)Event(at,"MARK");
                        ExpireOpening(at,intent,"FILL_FINANCING_AUTHORITY_UNKNOWN");continue;
                    }
                    Event(at,"MARK");
                    TryReconstructAnnualPeak(at);
                    var offer=intent.Source;decimal entry=NativeExecutableEconomics.EntryPrice(q,offer.Side,0);
                    decimal mid=offer.Anchor+offer.Scale*offer.Mean,spread=q.Ask-q.Bid;
                    var expected=ProjectBid(q,mid);
                    decimal? funding=env.ProjectedFinance(offer.Symbol,at,offer.End,offer.Side,intent.Units,at,q);
                    decimal net=mid>0?NativeExecutableEconomics.EstimateNet(q,expected,offer.Side,intent.Units,entry,
                        offer.Side>0?expected.Bid:expected.Ask,0):-1;
                    var s=ledger.Summary(at);
                    decimal newRisk=Math.Max(offer.RiskPerUnit,(-NativeExecutableEconomics.EstimateNet(q,q,offer.Side,intent.Units,entry,offer.MonetaryRiskStop,0)-Math.Min(0,funding??0))/intent.Units);
                    decimal ownRisk=intent.Units*offer.RiskPerUnit,ownMargin=intent.Units*offer.UnitMargin;
                    decimal? fundedRiskPeak=RiskPeak(s);
                    bool distributionFill=true;
                    if(env.RobustPolicy)
                    {
                        var d=env.MonetaryDistribution(offer,q,intent.Units,at);
                        if(d is null||s.LiquidationEquityEur is not decimal e)distributionFill=false;
                        else
                        {
                            var u=NativeRobustEconomicUtility.Evaluate(d.Value.Nets,d.Value.Weights,d.Value.Days,e,calendarDistances:env.JointPolicy);
                            distributionFill=IsIndependentObservation||u.LowerMeanEur>0&&u.LowerExpectedLog>0;
                            admissions.Add(new{At=at,intent.Id,intent.RequestedAt,offer.Symbol,offer.Side,AuthorityEnd=offer.End,Decision="ROBUST_FILL_DISTRIBUTION_REVALIDATION",Units=intent.Units,
                                ScenarioNetEur=d.Value.Nets,ScenarioWeights=d.Value.Weights,ScenarioDays=d.Value.Days,
                                offer.H,ScenarioOrigins=OfferOrigins(offer),
                                EquityEur=e,u.MeanEur,u.LowerMeanEur,LowerExpectedLog=double.IsFinite(u.LowerExpectedLog)?(double?)u.LowerExpectedLog:null,
                                Admitted=distributionFill,IndependentObservationOnly=IsIndependentObservation,CompleteCycleOperands=env.LastCycleOperands,CalendarDistanceHac=env.JointPolicy,LatestMaturity=offer.LatestMaturity,
                                DistributionAuthority=env.PathMode>0?"MATCHED_M15_PATH_CURRENT_TERMS":offer.Cycles is null?"FROZEN_ENDPOINT_RESIDUAL_CURRENT_COSTS":"COMPLETE_REALIZED_CYCLE_RISK_SCALED_GROSS_CURRENT_COSTS"});
                            if(env.PathMode>0)admissions.Add(new{At=at,intent.Id,Decision="JOINT_PATH_FILL_REVALIDATION",intent.RequestedAt,Operands=env.LastPathOperands});
                        }
                        decimal requiredMargin=Math.Max(0,PendingMargin()-ownMargin)+intent.Units*q.MarginPerUnit;
                        distributionFill=distributionFill&&(!env.M.AnnualContinuitySelection||
                            env.ProspectiveChargeSupport(offer.Symbol,offer.Side,intent.Units,at)&&
                            offer.Side*(offer.Target-entry)>0m)&&s.FreeMarginEur is decimal fm&&PendingMarginFits(fm,requiredMargin)&&
                            s.LiquidationEquityEur is decimal fundedEquity&&intent.Units*newRisk<=fundedEquity*.10m&&
                            !NativeExecutableEconomics.TradeStopReached(offer.Side,offer.Side>0?q.Bid:q.Ask,offer.Stop);
                        admissions.Add(new{At=at,intent.Id,intent.RequestedAt,offer.Symbol,offer.Side,offer.H,AuthorityEnd=offer.End,Decision="ROBUST_FILL_OVERLAPPING_GATES",Units=intent.Units,
                            FundingKnown=funding.HasValue,FundingHistoryAllowsOpen=FundingAllowsOpen,FutureNetMeanEur=net,
                            FundingEstimateEur=funding,NewRiskEur=intent.Units*newRisk,EquityEur=s.LiquidationEquityEur,
                            s.ObservedPeakEur,PendingRequiredMarginEur=requiredMargin,FreeMarginEur=s.FreeMarginEur,
                            HeldAndPendingRiskEur=ReservedRisk(),OwnPreviouslyReservedRiskEur=ownRisk,
                            UnderwritingPeakEur=fundedRiskPeak,
                            GlobalProjectedRiskEur=s.LiquidationEquityEur is decimal ce&&fundedRiskPeak is decimal rp?rp-ce+ReservedRisk()+intent.Units*(newRisk-offer.RiskPerUnit):(decimal?)null,
                            IndividualRiskExceeded=s.LiquidationEquityEur is decimal ie&&intent.Units*newRisk>ie*.10m,
                            MarginExceeded=s.FreeMarginEur is not decimal me||!PendingMarginFits(me,requiredMargin),
                            OwnPreviouslyReservedMarginEur=ownMargin,OtherPendingMarginEur=Math.Max(0,PendingMargin()-ownMargin),
                            CurrentIntentMarginEur=intent.Units*q.MarginPerUnit,
                            StopAlreadyReached=NativeExecutableEconomics.TradeStopReached(offer.Side,offer.Side>0?q.Bid:q.Ask,offer.Stop),
                            DistributionAndCurrentContractAllowed=distributionFill});
                    }
                    bool allowed=distributionFill&&at<offer.End&&funding.HasValue&&(env.JointPolicy||net+funding.Value>0)&&s.LiquidationEquityEur is decimal eq&&
                        s.FreeMarginEur is decimal free&&free>PendingMargin()&&
                        fundedRiskPeak is decimal fp&&fp-eq+ReservedRisk()+intent.Units*(newRisk-offer.RiskPerUnit)<.30m*fp&&s.MaximumSampledDrawdown<.30m;
                    if(!allowed)
                    {
                        ExpireOpening(at,intent,"FILL_REVALIDATION_REFUSED");continue;
                    }
                    Event(at,"OPEN_FILL",intent.Id,offer.Symbol,offer.Side,intent.Units,entry,NativeFundedLedger.Fee(q,intent.Units,offer.Side),
                        q.MarginPerUnit,reason:"LATER_AUTHENTIC_QUOTE_CONDITIONAL_MODEL_FILL");
                    if(env.M.AnnualContinuitySelection)RecordContinuityConsumption(offer,"OPEN_FILL",intent.Id);
                    TrackContinuousConsumption(at,intent.Id,offer,"FILL");
                    held[intent.Id]=new(offer with{RiskPerUnit=newRisk},at,intent.Units*newRisk,intent.Units,
                        offer.ForecastOrigin>0?offer.ForecastOrigin:offer.At,at){EntryTarget=offer.Target,EntryEnd=offer.End,EntryH=offer.H};pending.Remove(intent.Id);
                }
            }
            foreach(var p in ledger.PositionSnapshot())
            {
                if(env.Direct(p.Symbol,at) is not {} quote)continue;
                if(pending.ContainsKey(p.Id)&&!env.RobustPolicy)continue;
                var h=held[p.Id];decimal executable=p.Side>0?quote.Bid:quote.Ask;
                if(NativeExecutableEconomics.TradeStopReached(p.Side,executable,h.Source.Stop))
                    Close(at,p,p.Units,"OBSERVED_TRADE_SIDE_STOP_TRIGGER");
                else if(p.Side*(executable-h.Source.Target)>=0&&(!env.RobustPolicy||
                    env.Quote(p.Symbol,at) is {} targetQuote&&NativeExecutableEconomics.LiquidationIncremental(targetQuote,p.Side,p.Units,p.EntryPrice!.Value)
                        +p.FinancingRemaining-p.EntryFeeRemaining>0m))
                    Close(at,p,p.Units,"FORECAST_MONETARY_TARGET_REACHED");
            }
        }
        public void PreservePartial(bool complete)
        {
            string root=Path.Combine(work,"protected");Directory.CreateDirectory(root);
            if(protectedSavedSequence!=sequence)
            {
                Write(Path.Combine(root,name+"-events.json"),facts);
                string target=Path.Combine(root,name+"-checkpoint.json");
                // Keep legacy bytes in unrelated existing protocols; the annual
                // native policy consumes the bounded streaming format.
                if(env.M.NativeAnnualJointOpening)
                {
                    string temporary=Path.Combine(work,"spool",name+"-preserve.tmp");
                    using(var checkpoint=new FileStream(temporary,FileMode.Create,FileAccess.ReadWrite,FileShare.None))
                    {ledger.WriteCheckpoint(checkpoint);checkpoint.Flush(true);}
                    File.Move(temporary,target,true);
                }
                else File.WriteAllText(target,ledger.Checkpoint());
                protectedSavedSequence=sequence;
            }
            Write(Path.Combine(root,name+"-status.json"),new{Complete=nativeComplete,StudyComplete=complete,Summary=ledger.Summary(),Orders=0});
            using var savedLedger=File.OpenRead(Path.Combine(root,name+"-checkpoint.json"));
            Write(Path.Combine(root,name+"-continuation.json"),new{Schema="MXM_ANNUAL_MONETARY_CONTINUATION_V1",Name=name,Complete=nativeComplete,
                LedgerSha256=Convert.ToHexString(SHA256.HashData(savedLedger)).ToLowerInvariant(),
                Held=held,Pending=pending,Sequence=sequence,UnknownFunding=unknownFunding,UnknownEquity=unknownEquity,
                ObservedGuardViolations=observedGuardViolations,PartialFills=partialFills,CurrentlyUnknown=currentlyUnknown,Rejects=rejects,FundingGaps=fundingGaps,Reallocations=reallocations,OwnCycles=ownCycles,
                 DeferredFundingCycles=deferredFundingCycles,FundingEvidence=env.M.ReconcileFundingCharges?env.FundingEvidenceSnapshot():null,
                 FundingSchedules=env.M.ReconcileFundingCharges?env.FundingScheduleSnapshot():null,
                 ResolvedFundingWindows=env.M.ReconcileFundingCharges?resolvedFundingWindows:null});
        }
        public void FinalizeNative(long at)
        {
            ExpireOpeningAuthority(at);Event(at,"MARK");if(env.RobustPolicy)FinalizeEconomicClock();nativeComplete=true;PreservePartial(false);
            if(env.M.NativeAnnualJointOpening)PreserveTerminalReportingInputs();
        }
        public object Finish(long at)
        {
            if(!nativeComplete)FinalizeNative(at);var s=ledger.Summary(at);
            if(env.M.SegmentFrom.HasValue)
            {
                WriteShards(output,name+"-money",money,env.RobustPolicy?128:2048);WriteShards(output,name+"-management",management,env.RobustPolicy?128:2048);WriteShards(output,name+"-admissions",admissions,env.RobustPolicy?128:2048);
            }
            else
            {
                Write(Path.Combine(output,name+"-money.json"),money);Write(Path.Combine(output,name+"-management.json"),management);
                Write(Path.Combine(output,name+"-admissions.json"),admissions);
            }
            if(env.RobustPolicy)WriteShards(output,name+"-finalized-clocks",finalizedClocks);
            Write(Path.Combine(output,name+"-monthly-restores.json"),monthly);
            Write(Path.Combine(output,name+"-closed.json"),ledger.ClosedFragments());
            Write(Path.Combine(output,name+"-summary.json"),s);
            if(env.M.NativeCompleteCycleLearning)SaveCompleteCycleFeedback();
            if(env.M.NativeAnnualJointOpening)SaveAnnualAuthority();
            Write(Path.Combine(output,name+"-funding-authority.json"),new{FundingAuthorityKnown=CurrentFundingKnown,
                FundingAdjustedEquityEur=CurrentFundingKnown?s.LiquidationEquityEur:null,Witnesses=fundingGaps.Values,
                Charges=ledger.FundingChargeSnapshot(),HistoricalUnknownWitnessCount=unknownFunding,
                CurrentChargeReconciliationEnabled=env.M.ReconcileFundingCharges,
                RawLedgerEquityExcludesUnsettledFunding=true,HistoricalBrokerAuthorityCertified=false});
            var restored=RestoreStreamedLedger();
            Check(restored.Summary()==ledger.Summary(),"PREFIX_COMMON_BOOK_RESTORE");
            return new{Name=name,ModelCashEur=s.CashEur,ModelLiquidationEquityEur=s.LiquidationEquityEur,
                ModelClosedNetEur=s.ClosedNetEur,CompleteEpisodes=s.CompleteRoundTrips,PartialCloseFills=partialFills,
                s.OpenPositions,s.PendingIntents,s.MaximumSampledDrawdown,UnknownFundingClocks=unknownFunding,
                UnknownEquityClocks=unknownEquity,ObservedDrawdownGuardViolations=observedGuardViolations,
                QualifiedPortfolioNetEur=(decimal?)null,FundingAdjustedLiquidationEquityEur=CurrentFundingKnown?s.LiquidationEquityEur:null,
                UnresolvedFundingWindows=fundingGaps.Count,Rejects=rejects,DistinctRestorePassed=true,
                ByInstrument=ledger.ClosedFragments().GroupBy(x=>x.Symbol).Select(g=>new{Symbol=g.Key,NetEur=g.Sum(x=>x.NetEur),
                    Episodes=g.Count(x=>x.CompletesRoundTrip),PartialFragments=g.Count(x=>!x.CompletesRoundTrip)}).ToArray()};
        }
    }
    static LedgerQuote ProjectBid(LedgerQuote quote,decimal projectedBid)=>quote with{Bid=projectedBid,Ask=projectedBid+quote.Ask-quote.Bid};
    static T Read<T>(string p)=>JsonSerializer.Deserialize<T>(File.ReadAllBytes(p),J)!;
    static void Write(string p,object value){using var stream=File.Create(p);JsonSerializer.Serialize(stream,value,J);}
    static void WriteShards(string root,string prefix,IEnumerable<object> rows,int maximumRows=2048)
    {
        var index=new List<object>();var batch=new List<object>(2048);int n=0;
        void Save()
        {
            string name=prefix+"-"+(n++).ToString("D5")+".json";string path=Path.Combine(root,name);
            Write(path,batch);using var file=File.OpenRead(path);
            index.Add(new{File=name,Rows=batch.Count,Sha256=Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant()});batch.Clear();
        }
        foreach(var row in rows){batch.Add(row);if(batch.Count==maximumRows)Save();}
        if(batch.Count>0)Save();Write(Path.Combine(root,prefix+"-index.json"),index);
    }
    // FreeMarginEur already excludes Held margin. Pending is reserved separately.
    // Use the existing strict fill ceiling for aggregate pending commitments at admission as well.
    static decimal PendingMarginHeadroom(decimal free,decimal otherPending)=>free*.70m-otherPending;
    static bool PendingMarginFits(decimal free,decimal aggregatePending)=>aggregatePending<PendingMarginHeadroom(free,0m);
    static void VerifyPendingMarginHeadroom()
    {
        Check(PendingMarginHeadroom(300m,100m)==110m,"PENDING_AGGREGATE_HEADROOM");
        Check(120m<.70m*(300m-100m)&&!PendingMarginFits(300m,100m+120m),"OLD_REQUEST_CAN_FAIL_UNCHANGED_FILL");
        Check(PendingMarginFits(300m,100m+109m)&&!PendingMarginFits(300m,100m+110m),"PENDING_STRICT_FILL_BOUNDARY");
        Check(PendingMarginHeadroom(300m,0m)==210m&&PendingMarginHeadroom(200m,120m)==20m,"HELD_MARGIN_ALREADY_EXCLUDED");
        Check(PendingMarginHeadroom(300m,220m)<0m,"NO_NEW_CAPACITY_WHEN_RESERVED_ABOVE_CEILING");
        Check(PendingMarginFits(300m,100m+109m)&&!PendingMarginFits(300m,100m+111m),"CURRENT_FILL_REPRICING_STILL_REQUIRED");
    }
    static void Check(bool b,string error){if(!b)throw new InvalidDataException(error);}
    static Tick? Next(BinaryReader reader)
    {
        int first=reader.BaseStream.ReadByte();if(first<0)return null;
        Span<byte> data=stackalloc byte[21];data[0]=(byte)first;reader.BaseStream.ReadExactly(data[1..]);
        return new(System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(data),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data[8..]),data[12],
            System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(data[13..]));
    }
    public static int Main(string[] args)
    {
        if(args is ["--priority-single-side-money",var priorityWork,var priorityOutput])return RecoverPriorityMoney(priorityWork,priorityOutput);
        if(args is ["--exposed-authority-source",var exposedWork,var exposedOutput])return DiagnoseExposedAuthority(exposedWork,exposedOutput);
        if(args is ["--funding-source-recovery",var recoveryWork,var recoveryOutput])return RecoverFundingSource(recoveryWork,recoveryOutput);
        if(args is ["--native-funding-discontinuity-readback",var gapWork,var gapOutput])return ReadNativeFundingDiscontinuity(gapWork,gapOutput);
        if(args is ["--funding-witness-readback",var witnessInput,var witnessOutput])return FundingWitnessReadback(witnessInput,witnessOutput);
        if(args is ["--funding-consumer-proof",var consumerPhase,var consumerRoot,var consumerOutput])return FundingConsumerProof(consumerPhase,consumerRoot,consumerOutput);
        if(args is ["--funding-charge-proof",var fundingPhase,var fundingPath])return FundingChargeProof(fundingPhase,fundingPath);
        if(args is ["--extract-terms",var source,var terms,var inventory])return ExtractTerms(source,terms,inventory);
        if(args is ["--authority-cases",var caseWork,var caseOutput])return DiagnoseOriginalAuthority(caseWork,caseOutput);
        if(args is ["--joint-cycle",var jointWork,var jointOutput])return EvaluateJointCycles(jointWork,jointOutput);
        if(args is ["--successor",var successorWork,var successorOutput])return EvaluateSuccessor(successorWork,successorOutput);
        if(args is ["--native-complementary-economic",var nativeWork,var nativeOutput])return EvaluateNativeComplementaryEconomic(nativeWork,nativeOutput);
        if(args is ["--native-complementary-economic-check"]){VerifyNativeComplementaryEconomic();return 0;}
        if(args is ["--annual-donor-consolidation",var annualDonorWork,var annualDonorOutput])return EvaluateRecoveredAnnualForecasts(annualDonorWork,annualDonorOutput,true);
        if(args is ["--annual-h2-observer-renewal",var annualH2Work,var annualH2Output])return EvaluateRecoveredAnnualForecasts(annualH2Work,annualH2Output,true,true);
        if(args is ["--annual-continuous-observer",var continuousWork,var continuousOutput])return EvaluateRecoveredAnnualForecasts(continuousWork,continuousOutput,true,true,true);
        if(args is ["--annual-continuous-observer-check"]){VerifyContinuousObserver();return 0;}
        if(args is ["--annual-h2-observer-renewal-check"]){VerifyAnnualObserverReleaseCausality();return 0;}
        if(args is ["--annual-donor-consolidation-check"]){NativeJointResidualRidge.SelfTest();NativeJointPathOpportunity.OrderedSelfTest();return 0;}
        if(args is ["--native-annual-recovered-forecasts",var recoveredWork,var recoveredOutput])return EvaluateRecoveredAnnualForecasts(recoveredWork,recoveredOutput);
        if(args is ["--annual-streamed-ledger-scale-check"]){VerifyStreamedLedgerScale();return 0;}
        if(args is ["--annual-independent-observation",var observationWork,var observationOutput])return EvaluateIndependentObservation(observationWork,observationOutput);
        if(args is ["--no-offer-census",var censusWork,var censusOutput])return EvaluateNoOfferCensus(censusWork,censusOutput);
        if(args is ["--annual-capital-frontier",var frontierWork,var frontierOutput])return EvaluateAnnualCapitalFrontier(frontierWork,frontierOutput);
        if(args is ["--annual-marginal-volume-frontier",var marginalWork,var marginalOutput])return EvaluateAnnualCapitalFrontier(marginalWork,marginalOutput,true);
        if(args is ["--joint-path-economic",var pathWork,var pathOutput])return EvaluateAnnualCapitalFrontier(pathWork,pathOutput,observerStudy:true,contextStudy:true,pathStudy:true);
        if(args is ["--joint-path-economic-check"]){NativeJointPathOpportunity.SelfTest();NativeResidualStressBudget.SelfTest();return 0;}
        if(args is ["--integrated-donor-cycle",var donorWork,var donorOutput])return EvaluateAnnualCapitalFrontier(donorWork,donorOutput,observerStudy:true,contextStudy:true,integratedStudy:true);
        if(args is ["--managed-cycle-context",var contextWork,var contextOutput])return EvaluateAnnualCapitalFrontier(contextWork,contextOutput,observerStudy:true,contextStudy:true);
        if(args is ["--annual-observer-common-capital",var commonWork,var commonOutput])return EvaluateAnnualCapitalFrontier(commonWork,commonOutput,observerStudy:true);
        if(args is ["--annual-causal-continuity-check"]){VerifyAnnualCausalSelection();return 0;}
        if(args is ["--annual-terminal-report-readback",var terminalWork,var terminalOutput])return RecoverTerminalReport(terminalWork,terminalOutput);
        if(args is ["--annual-prepared-money-readback",var cacheWork,var cacheOutput,var expectedRows])return ReadPreparedAnnualMoney(cacheWork,cacheOutput,long.Parse(expectedRows,System.Globalization.CultureInfo.InvariantCulture));
        if(args is ["--annual-prepared-money-check"]){VerifyPreparedAnnualMoney();return 0;}
        if(args is ["--charge-authority",var chargeWork,var chargeOutput])return DiagnoseChargeAuthority(chargeWork,chargeOutput);
        if(args is ["--check"])
        {
            VerifyContinuousObserver();
            CheckPrioritySingleSide();
            VerifyPendingMarginHeadroom();
            VerifyAnnualJointFrontier();
            VerifyMarginalVolumeSearch();
            Check(NativeExecutableEconomics.TradeStopReached(1,99,100)&&
                !NativeExecutableEconomics.TradeStopReached(-1,99,100),"EXECUTABLE_STOP_SIDES");
            
            var book=new NativeFundedLedger(30000);
            var q=new LedgerQuote("S",100,10,11,1,1,0,0,1);
            LedgerEvent E(long at,string kind,LedgerQuote[] quotes)=>new("fixture-"+at,at,kind,"p","S",1,1,
                kind=="OPEN_FILL"?11:0,0,kind=="OPEN_FILL"?1:0,0,0,0,1,"FIXTURE",new string('a',64),quotes);
            book.Apply(E(100,"REQUEST_OPEN",new[]{q}));
            book.Apply(E(101,"OPEN_FILL",new[]{q with{At=101}}));
            book.Apply(E(102,"MARK",Array.Empty<LedgerQuote>()) with{UnavailableQuoteSymbols=new[]{"S"}});
            Check(book.Summary().LiquidationEquityEur is null&&book.Summary().HistoryEvidenceIncomplete,"CONTRADICTORY_SOURCE_REMOVES_MARK");
            book.Apply(E(103,"MARK",new[]{q with{At=103}}));
            Check(book.Summary().LiquidationEquityEur is not null&&book.Summary().HistoryEvidenceIncomplete,"RECOVERY_PRESERVES_UNKNOWN_HISTORY");

            
            var r=new LedgerEvent("pending-1",104,"REQUEST_OPEN","p2","S",1,1,0,0,0,0,104,104,1,"NATIVE_CONDITIONAL_SELECTION",
                new string('b',64),new[]{q with{At=104}});
            book.Apply(r);
            bool expiryRejected=false;
            try{book.Apply(r with{EventId="bad-expiry",At=105,Kind="MODEL_OPEN_INTENT_EXPIRED",Reason="INVALID",Quotes=Array.Empty<LedgerQuote>()});}
            catch(ArgumentException){expiryRejected=true;}
            Check(expiryRejected&&book.Summary().PendingIntents==1,"INVALID_EXPIRY_CANNOT_RELEASE_PENDING");
            book.Apply(r with{EventId="valid-expiry",At=105,Kind="MODEL_OPEN_INTENT_EXPIRED",
                Reason="MODEL_UNTRANSMITTED_OPEN_FUNDED_FILL_REJECTED",Quotes=Array.Empty<LedgerQuote>()});
            Check(book.Summary().PendingIntents==0,"VALID_LOCAL_EXPIRY_RELEASES_UNFILLED_ONLY");

            var price=new LedgerQuote("BID_SOURCE",100,100,102,1,1,0,0,1);
            var projection=ProjectBid(price,110);
            Check(projection.Bid==110&&projection.Ask==112&&
                NativeExecutableEconomics.EstimateNet(price,projection,1,1,102,projection.Bid,0)==8&&
                NativeExecutableEconomics.EstimateNet(price,projection,-1,1,100,projection.Ask,0)==-12,"BID_TARGET_DIRECTIONAL_EXECUTABLE_MAPPING");
            
            decimal futureBid=110m;
            var fillProjection=ProjectBid(price,futureBid);
            Check(fillProjection.Bid==110m&&fillProjection.Ask==112m&&
                NativeExecutableEconomics.EstimateNet(price,fillProjection,1,1,102,fillProjection.Bid,0)==8m&&
                NativeExecutableEconomics.EstimateNet(price,fillProjection,-1,1,100,fillProjection.Ask,0)==-12m,
                "FILL_REVALIDATION_PRESERVES_ORIGINAL_BID_TERMINAL_BASIS");
            
            string journalPath=Path.Combine(Path.GetTempPath(),"mxm-journal-"+Guid.NewGuid().ToString("N")+".jsonl");
            try
            {
                using var journal=new RecordJournal<LedgerEvent>(journalPath,J);
                var value=new LedgerEvent("j",1,"MARK","","",0,.1234567890123456789012345678m,0,0,0,0,0,0,0,"fixture",
                    new string('a',64),Array.Empty<LedgerQuote>()){UnavailableQuoteSymbols=new[]{"S"}};
                journal.Add(value);
                Check(JsonSerializer.Serialize(journal.Single(),J)==JsonSerializer.Serialize(value,J),"ANNUAL_JOURNAL_EXACT_DECIMAL_EVENT_PARITY");
            }
            finally{File.Delete(journalPath);}

            Book.VerifyAsOfFundingAndProtectivePreemption();
            Book.VerifyJointChoiceAndConfirmedRelease();
            Book.VerifyDecisionSymmetricContinuation();
            VerifyClassifiedGapGeometry();
            VerifyFundedRiskPeakFloor();
            VerifyAnnualPeakIntervalSource();
            Book.VerifyAnnualRecoveryRetry();
            VerifyRobustEconomicUtility();
            VerifyOriginalFxRoutes();
            Book.VerifyPendingFundingGuard();
            VerifyFundingOperandAuthority();
            Console.WriteLine("ANNUAL_MONETARY_STREAM_CONTINUATION_LITERAL_PASS");return 0;
        }
        Check(args.Length==2,"PREFIX_ARGS");string work=args[0],output=args[1];
        var env=new EnvironmentData(work);Directory.CreateDirectory(output);
        var books=new[]{new Book("ENTRY_AND_PROTECTION",env,work,output),new Book("ECONOMIC_MANAGEMENT",env,work,output)};
        long segment=env.M.SegmentFrom??env.M.From;
        var clocks=Enumerable.Range(0,(int)((env.M.Until-segment)/60000)).Select(i=>segment+i*60000L)
            .Concat(env.Forecasts.Values.Where(x=>x.At>=segment&&x.At<env.M.Until).Select(x=>x.At)).Distinct().OrderBy(x=>x).ToArray();
        int clock=0;long groups=0;
        void MonthRestore(long at)
        {
            var date=DateTimeOffset.FromUnixTimeMilliseconds(at);
            if(at>segment&&date.Day==1&&at%Day==0){foreach(var b in books)b.MonthlyRestore(at);}
        }
        using var raw=File.OpenRead(Path.Combine(work,env.M.Ticks));
        using Stream tickStream=env.M.Ticks.EndsWith(".gz",StringComparison.Ordinal)?new GZipStream(raw,CompressionMode.Decompress,true):raw;
        using var reader=new BinaryReader(tickStream);
        Tick? next=Next(reader);
        bool complete=false;
        try
        {
        while(next is not null)
        {
            long at=next.At;
            while(clock<clocks.Length&&clocks[clock]<at){foreach(var b in books)b.Clock(clocks[clock]);
                MonthRestore(clocks[clock]);clock++;}
            do{env.Update(next);next=Next(reader);}while(next is not null&&next.At==at);
            if(clock<clocks.Length&&clocks[clock]==at){foreach(var b in books)b.Clock(at);MonthRestore(at);clock++;}
            foreach(var b in books)b.Tick(at);
            groups++;
        }
        while(clock<clocks.Length){foreach(var b in books)b.Clock(clocks[clock]);MonthRestore(clocks[clock]);clock++;}
        foreach(var b in books)b.FinalizeNative(env.M.Until-1);
        var results=books.Select(b=>b.Finish(env.M.Until-1)).ToArray();
        Write(Path.Combine(output,"summary.json"),new{Study,From=env.M.From,Until=env.M.Until,Books=results,RawTimestampGroups=groups,
            OriginalForecastsRefitted=0,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,AnnualQualification=false,
            HistoricalBrokerAuthorityCertified=false,ContinuousDrawdownCertified=false,IndependentConfirmation=false,CloudActivated=false});
        complete=true;
        return 0;
        }
        finally
        {
            foreach(var b in books)b.PreservePartial(complete);
            string privateRoot=Path.Combine(work,"protected");Directory.CreateDirectory(privateRoot);
            Write(Path.Combine(privateRoot,"market-continuation.json"),new{Schema="MXM_ANNUAL_MONETARY_MARKET_PREFIX_V1",Complete=complete,
                env.M.From,env.M.Until,LastReportedAt=complete?env.M.Until-1:(long?)null,Gap=env.Gap,
                Points=env.Points.Select(x=>new{Symbol=x.Key,BidAt=x.Value[0].At,Bid=x.Value[0].Value,AskAt=x.Value[1].At,Ask=x.Value[1].Value}).ToArray()});
        }
    }
}
