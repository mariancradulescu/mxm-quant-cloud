using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Mxm.Core;

public sealed record LedgerQuote(string Symbol,long At,decimal Bid,decimal Ask,decimal EurCredit,decimal EurDebit,
    decimal ExitFeePerUnit,decimal ExitFeeFloor,decimal MarginPerUnit)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public decimal? LiquidationSlippagePerSide { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public decimal? SellFeePerUnit { get; init; }

    // The existing ledger's monetary operands are one shared authority.
    // Timestamp, coverage, provenance and symbol binding remain the caller's
    // separate responsibility. A monetary-only projection needs no margin.
    internal bool HasExecutableMonetaryOperands()=>!string.IsNullOrWhiteSpace(Symbol)&&
        Bid>0m&&Ask>=Bid&&EurCredit>0m&&EurDebit>=EurCredit&&
        ExitFeePerUnit>=0m&&ExitFeeFloor>=0m&&SellFeePerUnit is not <0m;
    internal bool HasCapitalOperands()=>HasExecutableMonetaryOperands()&&
        MarginPerUnit>0m&&LiquidationSlippagePerSide is not <0m;
}
public sealed record LedgerEvent(string EventId,long At,string Kind,string PositionId,string Symbol,int Side,
    decimal Units,decimal ExecutionPrice,decimal FeeEur,decimal MarginPerUnit,decimal SlippagePerSide,
    long AvailableAt,long CalibratedThrough,long LatencyMs,string Reason,string EvidenceHash,LedgerQuote[] Quotes,
    decimal SignedFinancingEur=0)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ObservedExitSlippagePerSide { get; init; }
    // Explicit loss of usable source authority, including contradictory latest groups.
    // It removes a current mark, never an old missing-history witness or a position.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string[]? UnavailableQuoteSymbols { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public long? FundingFromExclusive { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool TracksLateFunding { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool ModelOpenRemainderCancelled { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequiresCommonTrajectoryAuthority { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? CommonTrajectoryDecisionHash { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public NativeStrictProtectionReceipt? StrictProtection { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public long? FundingChargeAt { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? FundingTermsSha256 { get; init; }
}
public sealed record LedgerPosition(string Id,string Symbol,int Side,decimal Units,decimal? EntryPrice,long EntryAt,
    decimal EntryFeeRemaining,decimal MarginPerUnit,decimal SlippagePerSide,LedgerQuote? EntryQuote,decimal FinancingRemaining,
    decimal EntryConversionRemaining=0,string MonetaryDomain="MODEL_REPLAY");
public sealed record LedgerClosedFragment(string PositionId,string Symbol,long OpenedAt,long ClosedAt,decimal Units,
    decimal GrossEur,decimal? SpreadEur,decimal? SlippageEur,decimal? ConversionEur,decimal CommissionsEur,
    decimal FinancingEur,decimal NetEur,bool CompletesRoundTrip,string Reason);
public sealed record LedgerClosedFundingSettlement(string EventId,string PositionId,string Symbol,int Side,
    decimal Units,long FromExclusive,long ThroughInclusive,long AvailableAt,long PostedAt,
    decimal SignedDeltaEur,string EvidenceHash);
public sealed record LedgerReconciledFragment(LedgerClosedFragment Original,decimal SignedLateFundingEur)
{
    public decimal NetEur => Original.NetEur+SignedLateFundingEur;
}
public sealed record LedgerState(string Version,decimal InitialCashEur,decimal CashEur,long Clock,decimal ObservedPeakEur,
    decimal MaximumSampledDrawdown,bool HistoryEvidenceIncomplete,Dictionary<string,LedgerQuote> Quotes,
    Dictionary<string,LedgerPosition> Positions,Dictionary<string,LedgerEvent> Pending,
    Dictionary<string,string> AppliedEventHashes,HashSet<string> UsedPositionIds,List<LedgerClosedFragment> Closed,
    string EventChainHash,string MonetaryDomain="MODEL_REPLAY")
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<LedgerClosedFundingSettlement>? ClosedFunding { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string,int>? FundingPositionSides { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool FinalizeClockSampling {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public long? LastFinalizedClock {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool ContinuousPeakUnbounded {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ModelContinuousPeakUpperEur {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public NativeModelPeakIntervalReceipt? StagedPeakInterval {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool SeparateObservedPeakBoundFromMissingSamples {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public decimal? UnderwritingPeakFloorEur {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string,NativeFundingCharge>? FundingCharges {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool TrackPeakRecovery {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<NativePeakRecoveryGap>? PeakRecoveryGaps {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<NativePeakRecoveryReceipt>? PeakRecoveryReceipts {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public NativePeakRecoverySource? StagedRecoverySource {get;init;}
}
public sealed record NativeModelPeakEvidence(long At,decimal ObservedFinalizedPeakEur,
    decimal? CompleteSampledPeakEur,decimal? DemonstrableContinuousUpperEur,long? LastFinalizedClock,
    bool MissingSampledHistory,bool UnboundedExposedInterval);
public sealed record LedgerSummary(decimal CashEur,decimal? LiquidationEquityEur,decimal? UsedMarginEur,
    decimal? FreeMarginEur,decimal ObservedPeakEur,decimal MaximumSampledDrawdown,int OpenPositions,int PendingIntents,
    int CompleteRoundTrips,decimal ClosedNetEur,bool HistoryEvidenceIncomplete,string EventChainHash,
    bool GlobalDrawdownCertified=false,bool BrokerStateReconciled=false,bool OrdersEnabled=false);

// Native funded position/cash lifecycle. Research/model execution facts are
// explicit inputs; this class submits no orders and manufactures no execution,
// historical-cost, source-authenticity or lifetime-peak certificate.
public sealed partial class NativeFundedLedger
{
    const string Version="mxm-native-funded-ledger-v3";
    static readonly JsonSerializerOptions Options=new(){NumberHandling=JsonNumberHandling.AllowReadingFromString};
    LedgerState state=new(Version,OwnerRiskAuthority.InitialCapitalEur,OwnerRiskAuthority.InitialCapitalEur,-1,OwnerRiskAuthority.InitialCapitalEur,0,false,new(),new(),new(),new(),new(),new(),new string('0',64));
    readonly long maximumStalenessMs;
    decimal closedNetEur;
    decimal heldLateFundingEur;
    int completeRoundTrips;

    bool ModeledOpenUnitsAgree(LedgerEvent request,LedgerEvent fill) =>
        fill.ModelOpenRemainderCancelled
            ?state.MonetaryDomain=="MODEL_REPLAY"&&request.TracksLateFunding&&
                request.Reason=="NATIVE_CONDITIONAL_SELECTION"&&
                fill.Reason=="LATER_AUTHENTIC_QUOTE_CONDITIONAL_MODEL_FILL"&&
                fill.Units>0m&&fill.Units<request.Units
            :fill.Units==request.Units;

    public NativeFundedLedger(long maximumStalenessMs=1000,bool finalizeClockSampling=false,
        bool separateObservedPeakBoundFromMissingSamples=false,bool trackPeakRecovery=false)
    {
        if(trackPeakRecovery&&(!finalizeClockSampling||!separateObservedPeakBoundFromMissingSamples))
            throw new ArgumentException("PEAK_RECOVERY_REQUIRES_SOURCE_BOUND_CLOCKS");
        if(maximumStalenessMs<0)throw new ArgumentException("NATIVE_LEDGER_STALENESS");
        if(separateObservedPeakBoundFromMissingSamples&&!finalizeClockSampling)
            throw new ArgumentException("MODEL_PEAK_BOUND_REQUIRES_FINALIZED_CLOCKS");
        this.maximumStalenessMs=maximumStalenessMs;
        if(finalizeClockSampling)state=state with{FinalizeClockSampling=true,
            SeparateObservedPeakBoundFromMissingSamples=separateObservedPeakBoundFromMissingSamples,
            TrackPeakRecovery=trackPeakRecovery};
    }
    // Historical immutable receipt verifier only: never used by broker recovery,
    // prospectively funded decisions, or the observation-only cBot. Its EUR200
    // modeled facts remain in a non-execution domain, never credited to EUR300.
    internal static NativeFundedLedger ForFrozenHistorical200Receipt()
    {
        var x=new NativeFundedLedger();
        x.state=x.state with {InitialCashEur=200m,CashEur=200m,
            ObservedPeakEur=200m,MonetaryDomain="FROZEN_MODELED_SETTLEMENT"};
        return x;
    }
    static string Hash(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
    internal static decimal Fee(LedgerQuote q,decimal units,int executionSide=1)
        =>Math.Max((executionSide<0?(q.SellFeePerUnit??q.ExitFeePerUnit):q.ExitFeePerUnit)*units,q.ExitFeeFloor);
    internal static decimal ConvertQuote(LedgerQuote q,decimal amount)=>amount*(amount>=0?q.EurCredit:q.EurDebit);
    LedgerQuote Quote(Dictionary<string,LedgerQuote> quotes,string symbol,long at)
    {
        if(!quotes.TryGetValue(symbol,out var q) || q.Symbol!=symbol || !q.HasCapitalOperands() ||
            q.At>at || at-q.At>maximumStalenessMs)
            throw new InvalidOperationException("NATIVE_LEDGER_HELD_MARK_UNKNOWN");
        return q;
    }
    decimal Floating(LedgerPosition p,LedgerQuote q)
    {
        if(p.MonetaryDomain!="MODEL_REPLAY")throw new InvalidOperationException("BROKER_FLOATING_AND_EXIT_COST_EVIDENCE_NOT_SUPPLIED");
        // A witnessed quote and an unsupported modeled execution price are
        // distinct. The existing unknown-mark path preserves the held book,
        // known margin and protective obligations without fabricating equity.
        return NativeExecutableEconomics.LiquidationIncrementalOrUnknown(q,p.Side,p.Units,
            p.EntryPrice??throw new InvalidOperationException("ENTRY_BASIS_UNKNOWN"),p.SlippagePerSide)
            ??throw new InvalidOperationException("NATIVE_LEDGER_HELD_EXECUTABLE_PRICE_UNKNOWN");
    }
    decimal Equity(Dictionary<string,LedgerQuote> quotes,long at)=>state.CashEur+
        state.Positions.Values.Sum(p=>Floating(p,Quote(quotes,p.Symbol,at)));
    void Reconcile(decimal? settlementNetEur=null,decimal? heldLateFunding=null)
    {
        decimal expected=state.InitialCashEur+(settlementNetEur??closedNetEur)-state.Positions.Values.Sum(p=>p.EntryFeeRemaining+p.EntryConversionRemaining)+
            state.Positions.Values.Sum(p=>p.FinancingRemaining)+(heldLateFunding??heldLateFundingEur);
        if(Math.Abs(expected-state.CashEur)>.000000001m)throw new InvalidOperationException("NATIVE_LEDGER_CASH_IDENTITY");
    }

    void AppendSettlement(LedgerClosedFragment settlement,decimal settledNet)
    {
        state.Closed.Add(settlement);
        closedNetEur=settledNet;
        if(settlement.CompletesRoundTrip)completeRoundTrips++;
    }

    void RecordFundingSide(string positionId,int side)
    {
        if(state.FundingPositionSides is null)
            state=state with {FundingPositionSides=new(StringComparer.Ordinal)};
        state.FundingPositionSides.TryAdd(positionId,side);
    }

    // Older funding-enabled checkpoints may predate the direction field.
    // Recover it only from an immutable OPEN_FILL committed to this ledger.
    internal void RecoverFundingDirections(IEnumerable<LedgerEvent> events)
    {
        foreach(var e in events.Where(e=>e.Kind=="OPEN_FILL" && e.Side is -1 or 1))
            if(state.FundingPositionSides?.ContainsKey(e.PositionId)!=true &&
               state.AppliedEventHashes.TryGetValue(e.EventId,out var hash) && hash==Hash(JsonSerializer.Serialize(e)))
                RecordFundingSide(e.PositionId,e.Side);
    }

    decimal ClosedUnitsSince(LedgerClosedFundingSettlement funding)
        =>state.Closed.Where(f=>f.PositionId==funding.PositionId && f.ClosedAt>=funding.ThroughInclusive)
            .Sum(f=>f.Units);

    static decimal AllocatedFunding(LedgerClosedFundingSettlement funding,decimal closedUnits)
        =>closedUnits==funding.Units?funding.SignedDeltaEur:
            funding.SignedDeltaEur*(closedUnits/funding.Units);

    void RebuildSettlementTotals()
    {
        closedNetEur=0m;
        completeRoundTrips=0;
        foreach(var settlement in state.Closed)
        {
            closedNetEur+=settlement.NetEur;
            if(settlement.CompletesRoundTrip)completeRoundTrips++;
        }
        heldLateFundingEur=0m;
        if(state.ClosedFunding is null)return;
        foreach(var funding in state.ClosedFunding)
        {
            decimal closed=AllocatedFunding(funding,ClosedUnitsSince(funding));
            closedNetEur+=closed;
            heldLateFundingEur+=funding.SignedDeltaEur-closed;
        }
    }
    public void Apply(LedgerEvent e)=>ApplyChecked(e,false);

    // Only the native request/fill authority can enter this path, after a fresh
    // economic decision. Bind the evidence to this exact pre-settlement ledger.
    // This is a modeled receipt, not a broker or historical-source certificate.
    internal void ApplyTrajectoryAuthorized(LedgerEvent e,NativeRemainingAuthorityDecision review,
        NativeRemainingActionProposal[] proposals)
    {
        if(!e.RequiresCommonTrajectoryAuthority||e.CommonTrajectoryDecisionHash is not null||
            e.Kind is not ("REQUEST_CLOSE" or "CLOSE_FILL")||!review.MatchedScenarioSupport||
            !review.Decision.ComparableSubsetSuperiority||review.Decision.SupportedAlternatives<2||
            proposals.Length==0||proposals.Any(p=>p.CommonTrajectories is null||p.KnownAt>e.At)||
            !state.Positions.TryGetValue(e.PositionId,out var held)||held.Symbol!=e.Symbol||held.Side!=e.Side||
            held.Units-e.Units!=review.Decision.ResidualUnits||e.Units<=0m||
            review.Decision.Action!=(e.Units==held.Units?"CLOSE":"REDUCE")||
            !review.Distributions.Any(d=>d.ResidualUnits==review.Decision.ResidualUnits))
            throw new ArgumentException("NATIVE_LEDGER_TRAJECTORY_DECISION_UNSUPPORTED");
        state.Pending.TryGetValue(e.PositionId,out var pending);
        if(e.Kind=="CLOSE_FILL"&&(pending is null||pending.CommonTrajectoryDecisionHash is null||
            pending.EvidenceHash!=e.EvidenceHash||pending.Units!=e.Units||pending.Side!=e.Side||pending.Reason!=e.Reason))
            throw new ArgumentException("NATIVE_LEDGER_TRAJECTORY_REQUEST_BINDING");
        var bound=e with{CommonTrajectoryDecisionHash=NativeActionTargets.Hash(new{
            Book=state.EventChainHash,Clock=state.Clock,Pending=pending,Fact=e,Review=review,Proposals=proposals})};
        ApplyChecked(bound,true);
    }

    void ApplyChecked(LedgerEvent e,bool trajectoryAuthorized,bool protectionAuthorized=false)
    {
        if(e.Kind is "CLOSED_FUNDING_SETTLEMENT" or FundingChargeDueKind or FundingChargeSettlementKind)
        {
            var previous=state;
            try {Apply(e,validateSummary:false,trajectoryAuthorized:trajectoryAuthorized,protectionAuthorized:protectionAuthorized);}
            catch {state=previous;throw;}
        }
        else if(e.Kind=="CLOSE_FILL" && state.ClosedFunding?.Any(f=>f.PositionId==e.PositionId)==true)
            ApplyOwnedResearchFact(e,trajectoryAuthorized,protectionAuthorized);
        else Apply(e,validateSummary:false,trajectoryAuthorized:trajectoryAuthorized,protectionAuthorized:protectionAuthorized);
    }

    // The engine owns this model book. Stage only mutable live exposure;
    // the event identities and settlements are appended after validation.
    internal void ApplyOwnedResearchFact(LedgerEvent fact)=>ApplyOwnedResearchFact(fact,false);
    void ApplyOwnedResearchFact(LedgerEvent fact,bool trajectoryAuthorized,bool protectionAuthorized=false)
    {
        var previous=state;
        if(fact.Kind!="MARK")
            state=state with {
                Positions=new(state.Positions,StringComparer.Ordinal),
                Pending=new(state.Pending,StringComparer.Ordinal)
            };
        try {Apply(fact,validateSummary:true,trajectoryAuthorized:trajectoryAuthorized,protectionAuthorized:protectionAuthorized);}
        catch
        {
            state=previous;
            throw;
        }
    }

    void Apply(LedgerEvent e,bool validateSummary,bool trajectoryAuthorized=false,bool protectionAuthorized=false)
    {
        if(state.MonetaryDomain!="MODEL_REPLAY")throw new InvalidOperationException("EXECUTION_DOMAIN_MISMATCH_NO_MODEL_FILL_ON_RECOVERED_BOOK");
        string hash=Hash(JsonSerializer.Serialize(e));
        if(state.AppliedEventHashes.TryGetValue(e.EventId,out var seen))
        {
            if(seen!=hash)throw new InvalidOperationException("NATIVE_LEDGER_CONFLICTING_EVENT");
            if(validateSummary)_=Summary();
            return;
        }
        if(e.RequiresCommonTrajectoryAuthority!=trajectoryAuthorized||
            (e.CommonTrajectoryDecisionHash is not null)!=trajectoryAuthorized)
            throw new ArgumentException("NATIVE_LEDGER_TRAJECTORY_AUTHORITY_REQUIRED");
        if((e.StrictProtection is not null)!=protectionAuthorized||
            e.StrictProtection is not null&&e.Kind is not ("REQUEST_CLOSE" or "MODEL_GLOBAL_PROTECTION_SUPERSEDE" or "CLOSE_FILL"))
            throw new ArgumentException("NATIVE_LEDGER_STRICT_PROTECTION_AUTHORITY_REQUIRED");
        if(string.IsNullOrWhiteSpace(e.EventId) || e.At<0 || e.At<state.Clock || e.EvidenceHash.Length!=64 ||
            !e.EvidenceHash.All(Uri.IsHexDigit) || e.Quotes.Select(q=>q.Symbol).Distinct().Count()!=e.Quotes.Length)
            throw new ArgumentException("NATIVE_LEDGER_EVENT_CONTRACT");
        if(state.FinalizeClockSampling && (state.LastFinalizedClock==e.At ||
            e.At>state.Clock&&state.Clock>=0&&state.LastFinalizedClock!=state.Clock))
            throw new InvalidOperationException("MODEL_CLOCK_MUST_BE_FINALIZED_BEFORE_ADVANCE_OR_REOPEN");
        bool advancing=state.FinalizeClockSampling&&e.At>state.Clock;
        var interval=advancing?state.StagedPeakInterval:null;
        if(interval is not null&&(interval.From!=state.Clock||interval.Through!=e.At||interval.PreviousBookHash!=state.EventChainHash))
            throw new InvalidOperationException("MODEL_PEAK_INTERVAL_CLOCK_OR_BOOK_MISMATCH");
        bool unboundedBetweenClocks=advancing&&state.Positions.Count>0&&interval is null;
        var recoveryGap=state.TrackPeakRecovery&&unboundedBetweenClocks?
            MakePeakRecoveryGap(state.Clock,e.At,"EXPOSED_INTERVAL",state.StagedRecoverySource):null;
        if(state.TrackPeakRecovery&&e.Kind is ("FINANCING" or "CLOSED_FUNDING_SETTLEMENT"))
            throw new ArgumentException("PEAK_RECOVERY_REQUIRES_UNIQUE_CONTRACT_CHARGES");
        var quotes=new Dictionary<string,LedgerQuote>(state.Quotes,StringComparer.Ordinal);
        var unavailable=e.UnavailableQuoteSymbols??Array.Empty<string>();
        if(unavailable.Any(string.IsNullOrWhiteSpace)||unavailable.Distinct(StringComparer.Ordinal).Count()!=unavailable.Length||
            unavailable.Intersect(e.Quotes.Select(q=>q.Symbol),StringComparer.Ordinal).Any())
            throw new ArgumentException("NATIVE_LEDGER_QUOTE_AVAILABILITY_CONFLICT");
        foreach(string symbol in unavailable)quotes.Remove(symbol);
        foreach(var q in e.Quotes)
        {
            if(!q.HasCapitalOperands() || q.At>e.At || e.At-q.At>maximumStalenessMs ||
                (quotes.TryGetValue(q.Symbol,out var old) && (q.At<old.At || q.At==old.At && q!=old)))
                throw new ArgumentException("NATIVE_LEDGER_QUOTE_CONTRACT");
            quotes[q.Symbol]=q;
        }
        // Validate and calculate before mutating monetary/position state.
        LedgerClosedFragment? settlement=null;
        LedgerClosedFundingSettlement? closedFunding=null;
        int? fundingSide=null;
        decimal realizedLateFunding=0m,heldFundingAfter=heldLateFundingEur;
        if(e.Kind!="CLOSED_FUNDING_SETTLEMENT" && e.FundingFromExclusive.HasValue)
            throw new ArgumentException("NATIVE_LEDGER_UNEXPECTED_FUNDING_WINDOW");
        if(e.Kind is not (FundingChargeDueKind or FundingChargeSettlementKind)&&
            (e.FundingChargeAt.HasValue||e.FundingTermsSha256 is not null))
            throw new ArgumentException("NATIVE_LEDGER_UNEXPECTED_CHARGE_IDENTITY");
        if(e.Kind!="REQUEST_OPEN" && e.TracksLateFunding)
            throw new ArgumentException("NATIVE_LEDGER_UNEXPECTED_FUNDING_DIRECTION_REQUEST");
        switch(e.Kind)
        {
            case "REQUEST_OPEN":
                if(!FundingChargeAuthorityKnown)throw new InvalidOperationException("NATIVE_LEDGER_FUNDING_CHARGE_AUTHORITY_UNKNOWN");
                if(string.IsNullOrWhiteSpace(e.PositionId) || string.IsNullOrWhiteSpace(e.Symbol) || e.Side is not (-1 or 1) ||
                    e.Units<=0 || e.AvailableAt>e.At || e.CalibratedThrough>e.AvailableAt || e.CalibratedThrough<0 ||
                    e.LatencyMs<=0 || state.UsedPositionIds.Contains(e.PositionId) || state.Pending.ContainsKey(e.PositionId))
                    throw new ArgumentException("NATIVE_LEDGER_OPEN_INTENT");
                // A past missing mark remains disclosed, but must not permanently
                // prevent conditional model decisions once current marks recover.
                // No broker/trading certificate follows from this research path.
                try { _=Equity(quotes,e.At); }
                catch(InvalidOperationException) { throw new ArgumentException("NATIVE_LEDGER_CURRENT_HOLDING_MARK_UNKNOWN"); }
                state.Pending.Add(e.PositionId,e);break;
            case "REQUEST_CLOSE":
                if(e.RequiresCommonTrajectoryAuthority&&e.Reason!=NativeRemainingCloseExecution.Reason&&e.Reason!=NativeRemainingReductionExecution.Reason ||!state.Positions.TryGetValue(e.PositionId,out var closePosition) || closePosition.Symbol!=e.Symbol ||
                    e.LatencyMs<=0 || state.Pending.ContainsKey(e.PositionId) ||
                    e.Reason==NativeRemainingCloseExecution.Reason&&
                    (e.Side!=closePosition.Side||e.Units!=closePosition.Units)||
                    NativeSimulatedCloseLifecycle.IsReductionReason(e.Reason) &&
                    (e.Side!=closePosition.Side || e.Units<=0m || e.Units>=closePosition.Units))
                    throw new ArgumentException("NATIVE_LEDGER_CLOSE_INTENT");
                state.Pending.Add(e.PositionId,e);break;
            case NativeProtectiveIntentPriority.AuthorityKind:
                if(state.MonetaryDomain!="MODEL_REPLAY" ||
                    !state.Positions.TryGetValue(e.PositionId,out var authorityPosition) ||
                    authorityPosition.MonetaryDomain!="MODEL_REPLAY" ||
                    !state.Pending.TryGetValue(e.PositionId,out var authorityPrior) ||
                    authorityPrior.Kind!="REQUEST_CLOSE" ||
                    !NativeProtectiveIntentPriority.IsLocalEconomic(authorityPrior.Reason) ||
                    !NativeProtectiveIntentPriority.IsAuthorityReason(e.Reason) ||
                    e.Symbol!=authorityPosition.Symbol || e.Side!=authorityPosition.Side ||
                    e.Units!=authorityPosition.Units || e.At<authorityPrior.At || e.LatencyMs<=0 ||
                    e.ExecutionPrice!=0m || e.FeeEur!=0m || e.SignedFinancingEur!=0m || e.Quotes.Length!=0)
                    throw new ArgumentException("MODEL_AUTHORITY_PROTECTION_SUPERSESSION_INVALID");
                state.Pending[e.PositionId]=e with{Kind="REQUEST_CLOSE"};break;
            case "MODEL_GLOBAL_PROTECTION_SUPERSEDE":
                // Only a local, never-transmitted economic intent may be
                // replaced. Native stop/full protective instructions are not cancelled.
                if(!state.Positions.TryGetValue(e.PositionId,out var superseded)||
                    !state.Pending.TryGetValue(e.PositionId,out var priorReduction)||
                    priorReduction.Kind!="REQUEST_CLOSE"||
                    !NativeProtectiveIntentPriority.CanSupersede(priorReduction.Reason,e.Kind)||
                    e.Symbol!=superseded.Symbol||e.Side!=superseded.Side||e.Units!=superseded.Units||
                    e.At<priorReduction.At||e.LatencyMs<=0||
                    e.Reason!=NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason||
                    e.ExecutionPrice!=0m||e.FeeEur!=0m||e.SignedFinancingEur!=0m||e.Quotes.Length!=0)
                    throw new ArgumentException("MODEL_GLOBAL_PROTECTION_SUPERSESSION_INVALID");
                state.Pending[e.PositionId]=e with{Kind="REQUEST_CLOSE"};break;
            case "MODEL_NATIVE_STOP_TRIGGER":
                if(state.MonetaryDomain!="MODEL_REPLAY" ||
                   !state.Positions.TryGetValue(e.PositionId,out var protectedPosition) ||
                   e.At<=protectedPosition.EntryAt || e.Symbol!=protectedPosition.Symbol ||
                   e.Side!=protectedPosition.Side || e.Units!=protectedPosition.Units || e.LatencyMs<=0 ||
                   e.ExecutionPrice!=0m || e.FeeEur!=0m || e.Quotes.Length!=0 ||
                   e.Reason!=NativeUnifiedPortfolioEngine.NativeStopModelReason ||
                   state.Pending.TryGetValue(e.PositionId,out var previousClose) &&
                      (previousClose.Kind!="REQUEST_CLOSE" || previousClose.Reason==e.Reason ||
                       !previousClose.Reason.StartsWith("MODEL_UNTRANSMITTED_",StringComparison.Ordinal)))
                    throw new ArgumentException("NATIVE_LEDGER_MODEL_STOP_TRIGGER");
                state.Pending[e.PositionId]=e with { Kind="REQUEST_CLOSE" };break;
            case "OPEN_FILL":
                if(!FundingChargeAuthorityKnown)throw new InvalidOperationException("NATIVE_LEDGER_FUNDING_CHARGE_AUTHORITY_UNKNOWN");
                if(!state.Pending.TryGetValue(e.PositionId,out var request) || request.Kind!="REQUEST_OPEN" ||
                    request.Symbol!=e.Symbol || request.Side!=e.Side || !ModeledOpenUnitsAgree(request,e) || e.At<request.At+request.LatencyMs ||
                    e.ExecutionPrice<=0 || e.FeeEur<0 || e.MarginPerUnit<=0 || e.SlippagePerSide<0 || e.SlippagePerSide!=request.SlippagePerSide)
                    throw new ArgumentException("NATIVE_LEDGER_OPEN_FILL");
                var entryQuote=Quote(quotes,e.Symbol,e.At);
                decimal expectedPrice=NativeExecutableEconomics.EntryPrice(entryQuote,e.Side,e.SlippagePerSide);
                if(e.ExecutionPrice!=expectedPrice || Math.Abs(e.FeeEur-Fee(entryQuote,e.Units,e.Side))>.000000001m)
                    throw new ArgumentException("NATIVE_LEDGER_MODELED_FILL_COST_BINDING");
                var position=new LedgerPosition(e.PositionId,e.Symbol,e.Side,e.Units,e.ExecutionPrice,e.At,e.FeeEur,
                    e.MarginPerUnit,e.SlippagePerSide,entryQuote,0);
                decimal projected=Equity(quotes,e.At)-e.FeeEur+Floating(position,entryQuote);
                decimal margin=state.Positions.Values.Sum(p=>Math.Max(p.MarginPerUnit,Quote(quotes,p.Symbol,e.At).MarginPerUnit)*p.Units)+Math.Max(e.MarginPerUnit,entryQuote.MarginPerUnit)*e.Units;
                if(projected<=margin || projected<=0)throw new InvalidOperationException("NATIVE_LEDGER_UNFINANCED_MODEL_FILL");
                if(request.TracksLateFunding)fundingSide=position.Side;
                state=state with {CashEur=state.CashEur-e.FeeEur};state.Positions.Add(e.PositionId,position);state.Pending.Remove(e.PositionId);break;
            case "CLOSE_FILL":
                if(!state.Positions.TryGetValue(e.PositionId,out var closedPosition) || !state.Pending.TryGetValue(e.PositionId,out var close) ||
                    close.Kind!="REQUEST_CLOSE" || close.RequiresCommonTrajectoryAuthority!=e.RequiresCommonTrajectoryAuthority || close.Symbol!=e.Symbol || closedPosition.Symbol!=e.Symbol ||
                    closedPosition.Side!=e.Side || e.At<close.At+close.LatencyMs || e.Units<=0 || e.Units>closedPosition.Units || e.FeeEur<0 ||
                    close.StrictProtection!=e.StrictProtection||
                    close.StrictProtection is not null&&(!protectionAuthorized||e.Units!=closedPosition.Units)||
                    // A modeled reduction is one exact, attributable close instruction.
                    // Ordinary close fragments and native-stop supersession retain their contracts.
                    NativeSimulatedCloseLifecycle.IsReductionReason(close.Reason) &&
                    (e.Reason!=close.Reason || e.Units!=close.Units) ||
                    NativeSimulatedCloseLifecycle.IsReductionReason(e.Reason) &&
                    e.Reason!=close.Reason ||
                    close.Reason==NativeRemainingCloseExecution.Reason&&
                    (e.Reason!=close.Reason||e.Units!=close.Units||e.Side!=closedPosition.Side)||
                    close.Reason==NativeUnifiedPortfolioEngine.NativeStopModelReason &&
                    (e.Reason!=close.Reason || e.Units!=closedPosition.Units || e.Side!=closedPosition.Side))
                    throw new ArgumentException("NATIVE_LEDGER_CLOSE_FILL");
                var entry=closedPosition.EntryQuote??throw new InvalidOperationException("MODEL_ENTRY_QUOTE_UNKNOWN");
                var q=Quote(quotes,closedPosition.Symbol,e.At);
                decimal exitSlippage=e.ObservedExitSlippagePerSide??closedPosition.SlippagePerSide;
                if(exitSlippage<0)throw new ArgumentException("NATIVE_LEDGER_MODELED_EXIT_SLIPPAGE");
                decimal outPrice=NativeExecutableEconomics.ExitPrice(closedPosition.Side>0?q.Bid:q.Ask,
                    closedPosition.Side,exitSlippage);
                if(e.ExecutionPrice!=outPrice || Math.Abs(e.FeeEur-Fee(q,e.Units,-closedPosition.Side))>.000000001m)
                    throw new ArgumentException("NATIVE_LEDGER_MODELED_EXIT_COST_BINDING");
                decimal fraction=e.Units/closedPosition.Units,entryFee=closedPosition.EntryFeeRemaining*fraction,finance=closedPosition.FinancingRemaining*fraction;
                var (gross,spread,slip,conversion,converted)=NativeExecutableEconomics.ClosedPriceMoney(
                    entry,q,closedPosition.Side,e.Units,closedPosition.EntryPrice??
                        throw new InvalidOperationException("ENTRY_BASIS_UNKNOWN"),outPrice,closedPosition.SlippagePerSide,exitSlippage);
                decimal net=converted-entryFee-e.FeeEur+finance;
                bool complete=e.Units==closedPosition.Units;
                settlement=new(closedPosition.Id,closedPosition.Symbol,closedPosition.EntryAt,e.At,e.Units,gross,spread,slip,conversion,entryFee+e.FeeEur,-finance,net,complete,e.Reason);
                if(state.ClosedFunding is not null)
                    foreach(var priorFunding in state.ClosedFunding.Where(f=>f.PositionId==e.PositionId))
                    {
                        decimal unitsAlreadyClosed=ClosedUnitsSince(priorFunding);
                        realizedLateFunding+=AllocatedFunding(priorFunding,unitsAlreadyClosed+e.Units)-
                            AllocatedFunding(priorFunding,unitsAlreadyClosed);
                    }
                heldFundingAfter-=realizedLateFunding;
                state=state with {CashEur=state.CashEur+converted-e.FeeEur};
                if(complete){state.Positions.Remove(closedPosition.Id);state.Pending.Remove(closedPosition.Id);}
                else
                {
                    state.Positions[closedPosition.Id]=closedPosition with {Units=closedPosition.Units-e.Units,EntryFeeRemaining=closedPosition.EntryFeeRemaining-entryFee,FinancingRemaining=closedPosition.FinancingRemaining-finance};
                    if(NativeSimulatedCloseLifecycle.IsReductionReason(close.Reason) &&
                       close.Units==e.Units)
                        state.Pending.Remove(closedPosition.Id);
                }
                break;
            // SIR1: entirely local, NEVER TRANSMITTED model close intent.
            // Unlike CONFIRMED_CANCEL, this never claims a broker acknowledgement,
            // cannot cancel a real broker order, and NEVER removes the held position.
            // New UCP1 MODEL-ONLY open intent: no real broker transmission.
            // Explicit cancellation cannot release an opened position: there
            // must not be one, and no broker-confirmed CANCEL is manufactured.
            case "MODEL_OPEN_INTENT_EXPIRED":
                if(!state.Pending.TryGetValue(e.PositionId,out var modelOpen) ||
                   modelOpen.Kind!="REQUEST_OPEN" ||
                   modelOpen.Reason!="NATIVE_CONDITIONAL_SELECTION" ||
                   state.Positions.ContainsKey(e.PositionId) ||
                   e.At<=modelOpen.At ||
                   e.Symbol!=modelOpen.Symbol ||e.Side!=modelOpen.Side ||
                   e.Units!=modelOpen.Units ||
                   e.Reason is not ("MODEL_UNTRANSMITTED_OPEN_RESPONSE_WINDOW_EXPIRED" or
                                    "MODEL_UNTRANSMITTED_OPEN_FUNDED_FILL_REJECTED") ||
                   e.Quotes.Length!=0 ||e.ExecutionPrice!=0m ||
                   e.FeeEur!=0m ||e.MarginPerUnit!=0m ||
                   e.SlippagePerSide!=0m)
                    throw new ArgumentException("MODEL_OPEN_EXPIRY_MUST_BE_UNTRANSMITTED");
                state.Pending.Remove(e.PositionId);break;
            case "MODEL_CLOSE_INTENT_EXPIRED":
                if(!state.Pending.TryGetValue(e.PositionId,out var staleClose) ||
                   staleClose.Kind!="REQUEST_CLOSE" ||
                   staleClose.Reason==NativeUnifiedPortfolioEngine.NativeStopModelReason ||
                   NativeSimulatedCloseLifecycle.IsPersistentProtection(staleClose.Reason) ||
                   !staleClose.Reason.StartsWith("MODEL_UNTRANSMITTED_",StringComparison.Ordinal) ||
                   !state.Positions.TryGetValue(e.PositionId,out var retained) ||
                   e.At<=staleClose.At ||
                   retained.Symbol!=e.Symbol || retained.Side!=e.Side ||
                   retained.Units!=e.Units ||
                   e.Reason!="MODEL_UNTRANSMITTED_CLOSE_RESPONSE_WINDOW_EXPIRED" ||
                   e.Quotes.Length!=0 || e.ExecutionPrice!=0m ||
                   e.FeeEur!=0m || e.MarginPerUnit!=0m ||
                   e.SlippagePerSide!=0m)
                    throw new ArgumentException("MODEL_CLOSE_INTENT_EXPIRY_NOT_PROVEN");
                state.Pending.Remove(e.PositionId);break;
            case "CONFIRMED_CANCEL":
                if(!state.Pending.TryGetValue(e.PositionId,out var cancelPending)||cancelPending.StrictProtection is not null||
                    string.IsNullOrWhiteSpace(e.Reason))
                    throw new ArgumentException("NATIVE_LEDGER_CANCELLATION_EVIDENCE");
                state.Pending.Remove(e.PositionId);break;
            case FundingChargeDueKind:
                RegisterFundingCharge(e);fundingSide=e.Side;break;
            case FundingChargeSettlementKind:
                closedFunding=SettleFundingCharge(e);
                if(closedFunding is not null)
                {
                    fundingSide=e.Side;
                    decimal alreadyClosed=ClosedUnitsSince(closedFunding);
                    realizedLateFunding=AllocatedFunding(closedFunding,alreadyClosed);
                    heldFundingAfter+=e.SignedFinancingEur-realizedLateFunding;
                    state=state with{CashEur=state.CashEur+e.SignedFinancingEur};
                }
                break;
            case "FINANCING":
                if(state.FundingCharges?.Values.Any(x=>x.PositionId==e.PositionId)==true)
                    throw new ArgumentException("NATIVE_LEDGER_MIXED_FUNDING_ACCOUNTING");
                if(!state.Positions.TryGetValue(e.PositionId,out var financed))throw new ArgumentException("NATIVE_LEDGER_FINANCING_POSITION");
                state.Positions[e.PositionId]=financed with {FinancingRemaining=financed.FinancingRemaining+e.SignedFinancingEur};
                state=state with {CashEur=state.CashEur+e.SignedFinancingEur};break;
            case "CLOSED_FUNDING_SETTLEMENT":
                if(state.FundingCharges?.Values.Any(x=>x.PositionId==e.PositionId&&
                    x.ChargeAt>e.FundingFromExclusive&&x.ChargeAt<=e.CalibratedThrough)==true)
                    throw new ArgumentException("NATIVE_LEDGER_MIXED_FUNDING_ACCOUNTING");
                if(e.FundingFromExclusive is not long from || from<0 || e.CalibratedThrough<=from ||
                    e.AvailableAt<e.CalibratedThrough || e.AvailableAt>e.At || e.Units<=0m ||
                    e.Side is not (-1 or 1) || e.SignedFinancingEur==0m ||
                    e.ExecutionPrice!=0m || e.FeeEur!=0m || e.MarginPerUnit!=0m ||
                    e.SlippagePerSide!=0m || e.LatencyMs!=0 ||
                    (e.Reason!="SUPPORTED_CLOSED_EXPOSURE_FUNDING_SETTLEMENT" &&
                      e.Reason!="CONDITIONAL_SCENARIO_FUNDING_MODEL_SETTLEMENT") ||
                    !state.Closed.Any(x=>x.PositionId==e.PositionId && x.Symbol==e.Symbol &&
                        x.OpenedAt<=from && x.ClosedAt==e.CalibratedThrough) ||
                    (state.ClosedFunding?.Any(x=>x.PositionId==e.PositionId &&
                        (x.FromExclusive==from || x.ThroughInclusive==e.CalibratedThrough))??false))
                    throw new ArgumentException("NATIVE_LEDGER_CLOSED_FUNDING_WINDOW");
                // An ended exposure starts at the original entry or the
                // immediately preceding reduction. A caller cannot rename or
                // shorten a settled window to create a second cash debit.
                var closing=state.Closed.Single(x=>x.PositionId==e.PositionId &&
                    x.Symbol==e.Symbol && x.ClosedAt==e.CalibratedThrough);
                long canonicalFrom=state.Closed.Where(x=>x.PositionId==e.PositionId &&
                    x.ClosedAt<e.CalibratedThrough).Select(x=>x.ClosedAt)
                    .DefaultIfEmpty(closing.OpenedAt).Max();
                if(from!=canonicalFrom)
                    throw new ArgumentException("NATIVE_LEDGER_CLOSED_FUNDING_START");
                // The window covers the pre-reduction exposure, not just the
                // units closed by the first fill. Later fills and remaining
                // units reconstruct that exposure without altering any fill.
                decimal exposureUnits=state.Closed.Where(x=>x.PositionId==e.PositionId &&
                    x.Symbol==e.Symbol && x.ClosedAt>=e.CalibratedThrough).Sum(x=>x.Units);
                state.Positions.TryGetValue(e.PositionId,out var remainder);
                int? side=state.FundingPositionSides?.GetValueOrDefault(e.PositionId);
                if((side is -1 or 1 ? side : remainder?.Side)!=e.Side ||
                    (remainder is not null && (remainder.Symbol!=e.Symbol || remainder.Side!=e.Side)))
                    throw new ArgumentException("NATIVE_LEDGER_CLOSED_FUNDING_BINDING");
                exposureUnits+=remainder?.Units??0m;
                if(exposureUnits!=e.Units)
                    throw new ArgumentException("NATIVE_LEDGER_CLOSED_FUNDING_UNITS");
                closedFunding=new(e.EventId,e.PositionId,e.Symbol,e.Side,e.Units,from,
                    e.CalibratedThrough,e.AvailableAt,e.At,e.SignedFinancingEur,e.EvidenceHash);
                fundingSide=e.Side;
                realizedLateFunding=AllocatedFunding(closedFunding,exposureUnits-(remainder?.Units??0m));
                heldFundingAfter+=e.SignedFinancingEur-realizedLateFunding;
                state=state with {CashEur=state.CashEur+e.SignedFinancingEur};break;
            case "MARK":break;
            default:throw new ArgumentException("NATIVE_LEDGER_UNKNOWN_EVENT");
        }
        state=state with {Quotes=quotes,Clock=e.At,EventChainHash=Hash(state.EventChainHash+hash),
            ContinuousPeakUnbounded=state.ContinuousPeakUnbounded||unboundedBetweenClocks,
            ModelContinuousPeakUpperEur=interval is null?state.ModelContinuousPeakUpperEur:
                Math.Max(state.ModelContinuousPeakUpperEur??state.ObservedPeakEur,interval.EquityUpperEur),
            StagedPeakInterval=advancing?null:state.StagedPeakInterval,
            StagedRecoverySource=advancing?null:state.StagedRecoverySource};
        if(recoveryGap is not null)AppendPeakRecoveryGap(recoveryGap);
        if(!state.FinalizeClockSampling&&(e.Kind is "MARK" or "OPEN_FILL" or "CLOSE_FILL" or "FINANCING" or "CLOSED_FUNDING_SETTLEMENT"))
        {
            try
            {
                decimal eq=Equity(quotes,e.At),peak=Math.Max(state.ObservedPeakEur,eq);
                state=state with {ObservedPeakEur=peak,MaximumSampledDrawdown=Math.Max(state.MaximumSampledDrawdown,1-eq/peak)};
            }
            catch(InvalidOperationException){state=state with {HistoryEvidenceIncomplete=true};}
        }
        decimal settledNet=closedNetEur+(settlement?.NetEur??0m)+realizedLateFunding;
        Reconcile(settledNet,heldFundingAfter);
        if(validateSummary)_=Summary();
        state.AppliedEventHashes.Add(e.EventId,hash);
        if(e.Kind=="REQUEST_OPEN")state.UsedPositionIds.Add(e.PositionId);
        if(fundingSide is int sideToPersist)RecordFundingSide(e.PositionId,sideToPersist);
        if(settlement is not null)AppendSettlement(settlement,settledNet);
        if(closedFunding is not null)
        {
            var adjustments=state.ClosedFunding is null?new List<LedgerClosedFundingSettlement>():
                new List<LedgerClosedFundingSettlement>(state.ClosedFunding);
            adjustments.Add(closedFunding);
            state=state with {ClosedFunding=adjustments};
        }
        closedNetEur=settledNet;
        heldLateFundingEur=heldFundingAfter;
    }
    // Only the finalized, fully funded clock contributes to sampled peak/DD.
    // Intra-clock MARK/FUNDING/fill ordering cannot create a fictitious peak.
    // No continuous historical upper bound is inferred from sampled marks.
    public void FinalizeModelClock(long at,bool fundingComplete,bool? contractualScheduleComplete=null,
        NativePeakRecoverySource? coveredRecoveryPoint=null)
    {
        if(!state.FinalizeClockSampling||state.MonetaryDomain!="MODEL_REPLAY"||
            state.Clock!=at||state.LastFinalizedClock==at)
            throw new InvalidOperationException("MODEL_CLOCK_FINALIZATION_IDENTITY");
        fundingComplete=fundingComplete&&FundingChargeAuthorityKnown;
        decimal? equity=fundingComplete?Summary(at).LiquidationEquityEur:null;
        if(equity is decimal eq)
        {
            decimal peak=Math.Max(state.ObservedPeakEur,eq);
            state=state with{ObservedPeakEur=peak,MaximumSampledDrawdown=Math.Max(state.MaximumSampledDrawdown,1m-eq/peak),
                ModelContinuousPeakUpperEur=state.ContinuousPeakUnbounded&&!state.TrackPeakRecovery?null:Math.Max(state.ModelContinuousPeakUpperEur??peak,peak)};
        }
        else
        {
            bool lost=!fundingComplete||!state.SeparateObservedPeakBoundFromMissingSamples||state.ModelContinuousPeakUpperEur is null;
            if(state.TrackPeakRecovery&&lost)
            {
                var gap=MakePeakRecoveryGap(at,at,"FINALIZED_POINT",null);
                var point=CapturePeakRecoveryPoint(at,fundingComplete,contractualScheduleComplete);
                if(point is null&&contractualScheduleComplete==true&&coveredRecoveryPoint is {} covered&&
                    ValidRecoverySource(gap,covered,at))point=covered;
                AppendPeakRecoveryGap(gap with{Source=point});
            }
            state=state with{HistoryEvidenceIncomplete=true,
                ContinuousPeakUnbounded=state.ContinuousPeakUnbounded||lost};
        }
        state=state with{LastFinalizedClock=at};
    }
    public NativeModelPeakEvidence ModelPeakEvidence(long at,bool fundingComplete)
    {
        if(!state.FinalizeClockSampling||state.Clock!=at)
            throw new InvalidOperationException("MODEL_PEAK_CLOCK_IDENTITY");
        fundingComplete=fundingComplete&&FundingChargeAuthorityKnown;
        var eq=fundingComplete?Summary(at).LiquidationEquityEur:null;
        bool sampledComplete=!state.HistoryEvidenceIncomplete&&eq.HasValue;
        // The current fully funded valuation is a conservative floor on the
        // sampled peak for an intra-clock underwriting calculation, not a
        // persisted final peak. Never label that floor a global upper bound.
        decimal? sampled=sampledComplete?Math.Max(state.ObservedPeakEur,eq!.Value):null;
        // A cumulative conditional upper bound exists only if every prior
        // exposed interval was proved from source ranges. A later covered
        // interval cannot erase an earlier gap. Current funded equity is
        // included, but not persisted as a peak until finalization.
        bool upperEligible=sampledComplete||state.SeparateObservedPeakBoundFromMissingSamples&&eq.HasValue;
        decimal? upper=upperEligible&&!state.ContinuousPeakUnbounded&&eq is decimal current
            ?Math.Max(state.ModelContinuousPeakUpperEur??state.ObservedPeakEur,Math.Max(state.ObservedPeakEur,current)):null;
        return new(at,state.ObservedPeakEur,sampled,upper,state.LastFinalizedClock,
            state.HistoryEvidenceIncomplete,state.ContinuousPeakUnbounded);
    }
    public bool MatchesRiskPeak(NativePortfolioLossBudget budget)
    {
        if(budget.At!=state.Clock||!budget.PeakSupported||budget.PeakEquity is not decimal peak||
            budget.LiquidationEquity is not decimal eq||Summary(budget.At).LiquidationEquityEur!=eq||
            peak<Math.Max(Math.Max(state.ObservedPeakEur,eq),state.UnderwritingPeakFloorEur??0m))return false;
        if(!budget.RequiresContinuousPeakUpper)return true;
        return state.FinalizeClockSampling&&ModelPeakEvidence(budget.At,true).DemonstrableContinuousUpperEur is decimal upper&&peak>=upper;
    }
    // Preserve the supplied conservative reference across an actual same-clock
    // settlement. The observed sample is only a lower constraint; it cannot
    // replace the upper. Newly supported higher bounds can only increase it.
    public NativePortfolioLossBudget? RebaseRiskAfterSettlement(NativePortfolioLossBudget before,
        NativeExposureLoss[] afterRoster)
    {
        if(before.At!=state.Clock||!before.PeakSupported||!before.LiquidationSupported||
            before.PeakEquity is not decimal prior||prior<=0m||Summary(before.At).LiquidationEquityEur is not decimal eq)
            return null;
        decimal upper=Math.Max(Math.Max(prior,Math.Max(state.ObservedPeakEur,eq)),state.UnderwritingPeakFloorEur??0m);
        if(before.RequiresContinuousPeakUpper)
        {
            if(!state.FinalizeClockSampling||
                ModelPeakEvidence(before.At,true).DemonstrableContinuousUpperEur is not decimal proven)return null;
            upper=Math.Max(upper,proven);
        }
        var result=before with{LiquidationEquity=eq,PeakEquity=upper,HeldAndPending=afterRoster};
        return MatchesRiskPeak(result)&&MatchesExposureRoster(result)?result:null;
    }
    // Persist only the conservative underwriting floor, not an observed
    // equity peak or a recovered historical sample. A post-settlement caller
    // cannot drop it by discarding a returned budget or restarting.
    internal void RetainSettledRiskPeak(NativePortfolioLossBudget supported)
    {
        if(!MatchesRiskPeak(supported)||!MatchesExposureRoster(supported))
            throw new InvalidOperationException("SETTLED_RISK_REFERENCE_MISMATCH");
        state=state with{UnderwritingPeakFloorEur=Math.Max(state.UnderwritingPeakFloorEur??0m,supported.PeakEquity!.Value)};
    }
    public decimal? ModelRiskBudgetPeak(long at,bool fundingComplete,bool requireContinuousUpper)
    {
        var evidence=ModelPeakEvidence(at,fundingComplete);
        decimal? basis=requireContinuousUpper?evidence.DemonstrableContinuousUpperEur:evidence.CompleteSampledPeakEur;
        return basis is decimal p?Math.Max(p,state.UnderwritingPeakFloorEur??0m):null;
    }
    // A necessary LOWER constraint for a fully funded model clock. This is
    // neither a continuous historical upper bound nor broker risk authority.
    // It does not record an intra-clock equity peak before settlement.
    public decimal? MinimumFundedRiskPeak(long at,bool fundingComplete)
    {
        if(state.MonetaryDomain!="MODEL_REPLAY"||at!=state.Clock||!fundingComplete||!FundingChargeAuthorityKnown||
            Summary(at).LiquidationEquityEur is not decimal equity)return null;
        return Math.Max(Math.Max(state.ObservedPeakEur,equity),state.UnderwritingPeakFloorEur??0m);
    }
    public decimal? RetainedUnderwritingPeakFloorEur=>state.UnderwritingPeakFloorEur;
    public LedgerSummary Summary(long? observedAt=null)
    {
        long valuationClock=observedAt??state.Clock;
        if(valuationClock<state.Clock)throw new ArgumentException("NATIVE_LEDGER_VALUATION_CLOCK_BEFORE_STATE");
        decimal? equity=null,margin=null;
        try {equity=Equity(state.Quotes,valuationClock);}
        catch(InvalidOperationException){}
        try {margin=ModeledUsedMargin(state.Quotes,valuationClock);}
        catch(InvalidOperationException){}
        if(!FundingChargeAuthorityKnown)equity=null;
        return new(state.CashEur,equity,margin,equity-margin,state.ObservedPeakEur,state.MaximumSampledDrawdown,
            state.Positions.Count,state.Pending.Count,completeRoundTrips,closedNetEur,
            state.HistoryEvidenceIncomplete,state.EventChainHash);
    }
    internal LedgerPosition[] PositionSnapshot()=>state.Positions.Values.ToArray();
    // Read-only, no checkpoint serialization or new market observation. The
    // authoritative ledger supplies the held fragment, not a caller copy.
    public NativeRemainingMoneyState? RemainingMoneyState(string positionId,long at,decimal minimumUnits,decimal unitStep)
    {
        if(at!=state.Clock||!state.Positions.TryGetValue(positionId,out var p)||
            p.MonetaryDomain!="MODEL_REPLAY"||!state.Quotes.TryGetValue(p.Symbol,out var mark)||mark.At!=at)
            return null;
        // Late settlements are already in cash; the held share is not in
        // Position.FinancingRemaining. Reconstruct the same allocation used
        // by RebuildSettlementTotals, without mutating positions or cash.
        decimal late=0m;
        if(state.ClosedFunding is not null)
            foreach(var funding in state.ClosedFunding.Where(x=>x.PositionId==positionId))
            {
                if(funding.PostedAt>at||funding.AvailableAt>at||funding.Symbol!=p.Symbol||
                    funding.Side!=p.Side||funding.Units<=0m)return null;
                decimal closed=ClosedUnitsSince(funding);
                if(closed<0m||closed+p.Units!=funding.Units)return null;
                late+=funding.SignedDeltaEur-AllocatedFunding(funding,closed);
            }
        // The modeled ledger's explicit entry-slippage fallback is also
        // used by Floating(); do not silently substitute zero for this mark.
        mark=mark with {LiquidationSlippagePerSide=mark.LiquidationSlippagePerSide??p.SlippagePerSide};
        return new(p,mark,at,at,state.EventChainHash,minimumUnits,unitStep)
            {BookedLateFundingAllocatedToHeld=late};
    }
    // Close requests do not create a second position or release existing
    // exposure. Only unfilled open requests add a separate commitment.
    public bool MatchesExposureRoster(NativePortfolioLossBudget budget)
    {
        if(budget.At!=state.Clock||state.MonetaryDomain!="MODEL_REPLAY"||
            budget.HeldAndPending.Select(x=>x.Identity).Distinct(StringComparer.Ordinal).Count()!=budget.HeldAndPending.Length)
            return false;
        var roster=state.Positions.Values.Select(p=>(Id:p.Id,p.Symbol,Pending:false,p.Units))
            .Concat(state.Pending.Values.Where(e=>e.Kind=="REQUEST_OPEN")
                .Select(e=>(Id:e.PositionId,e.Symbol,Pending:true,e.Units)))
            .OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        var supplied=budget.HeldAndPending.Select(x=>(Id:x.Identity,x.Symbol,x.Pending,x.Units))
            .OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        return roster.SequenceEqual(supplied);
    }
    public LedgerClosedFragment[] ClosedFragments()=>state.Closed.ToArray();
    public LedgerClosedFundingSettlement[] ClosedFundingSettlements()=>
        state.ClosedFunding?.ToArray()??Array.Empty<LedgerClosedFundingSettlement>();
    public LedgerReconciledFragment[] ReconciledFragments(string positionId,long asOf)
    {
        var parts=state.Closed.Where(f=>f.PositionId==positionId && f.ClosedAt<=asOf).ToArray();
        var funding=state.ClosedFunding?.Where(f=>f.PositionId==positionId && f.PostedAt<=asOf).ToArray();
        var reconciled=parts.Select(f=>new LedgerReconciledFragment(f,0m)).ToArray();
        if(funding is null)return reconciled;
        foreach(var adjustment in funding)
        {
            decimal units=0m,priorShare=0m;
            for(int i=0;i<parts.Length;i++)
            {
                if(parts[i].ClosedAt<adjustment.ThroughInclusive)continue;
                units+=parts[i].Units;
                decimal share=AllocatedFunding(adjustment,units);
                reconciled[i]=reconciled[i] with {SignedLateFundingEur=reconciled[i].SignedLateFundingEur+share-priorShare};
                priorShare=share;
            }
        }
        return reconciled;
    }
    internal LedgerClosedFragment LastClosedRoundTrip(string positionId)
        =>state.Closed.Last(x=>x.PositionId==positionId&&x.CompletesRoundTrip);
    internal LedgerClosedFragment[] ClosedFragments(string positionId)
        =>state.Closed.Where(x=>x.PositionId==positionId).ToArray();
    internal bool MatchesPendingTrajectoryAuthority(string positionId,bool required)=>
        state.Pending.TryGetValue(positionId,out var p)&&p.Kind=="REQUEST_CLOSE"&&p.RequiresCommonTrajectoryAuthority==required;
    public string Checkpoint()
    {
        string payload=JsonSerializer.Serialize(state);
        var envelope=new {Payload=payload,Sha256=Hash(payload),MaximumStalenessMs=maximumStalenessMs};
        return payload.Length<=NativeHistoricalCheckpointJson.ChunkCharacters?JsonSerializer.Serialize(envelope):
            JsonSerializer.Serialize(envelope,NativeHistoricalCheckpointJson.Options);
    }
    public static NativeFundedLedger Restore(string checkpoint)
    {
        if(checkpoint.StartsWith(StreamHeaderPrefix,StringComparison.Ordinal))
        {
            using var stream=new System.IO.MemoryStream(Encoding.UTF8.GetBytes(checkpoint),false);
            return RestoreCheckpoint(stream);
        }
        using var d=JsonDocument.Parse(checkpoint);var root=d.RootElement;
        string payload=root.GetProperty("Payload").Deserialize<string>(NativeHistoricalCheckpointJson.Options)
            ??throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_STATE");
        if(Hash(payload)!=root.GetProperty("Sha256").GetString())throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_HASH");
        var restored=JsonSerializer.Deserialize<LedgerState>(payload,Options) ?? throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_STATE");
        return RestoreState(restored,root.GetProperty("MaximumStalenessMs").GetInt64());
    }
    static NativeFundedLedger RestoreState(LedgerState restored,long staleness)
    {
        if(restored.Version is not ("mxm-native-funded-ledger-v1" or "mxm-native-funded-ledger-v2" or Version) || !(restored.InitialCashEur==OwnerRiskAuthority.InitialCapitalEur ||
             (restored.InitialCashEur==200m && restored.MonetaryDomain=="FROZEN_MODELED_SETTLEMENT")) ||
           restored.ObservedPeakEur<restored.InitialCashEur || restored.MaximumSampledDrawdown<0 ||
           restored.UnderwritingPeakFloorEur is <=0m)
            throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_VERSION_OR_CAPITAL");
        restored=restored with {Version=Version,MonetaryDomain=restored.MonetaryDomain??"MODEL_REPLAY"};
        if(restored.MonetaryDomain is not ("MODEL_REPLAY" or "BROKER_EXECUTION_FACT" or "FROZEN_MODELED_SETTLEMENT"))
            throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_MONETARY_DOMAIN");
        if(restored.Quotes.Any(x=>x.Value is null||x.Key!=x.Value.Symbol||
            !x.Value.HasCapitalOperands()||x.Value.At>restored.Clock))
            throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_QUOTE_AUTHORITY");
        if(restored.FinalizeClockSampling&&(restored.LastFinalizedClock>restored.Clock||
            restored.LastFinalizedClock is null&&restored.Clock>=0&&restored.AppliedEventHashes.Count==0))
            throw new ArgumentException("MODEL_CLOCK_CHECKPOINT_IDENTITY");
        if(restored.SeparateObservedPeakBoundFromMissingSamples&&(!restored.FinalizeClockSampling||restored.MonetaryDomain!="MODEL_REPLAY"))
            throw new ArgumentException("MODEL_PEAK_BOUND_CHECKPOINT_DOMAIN");
        foreach(var key in restored.Positions.Keys.ToArray())restored.Positions[key]=restored.Positions[key] with {MonetaryDomain=restored.Positions[key].MonetaryDomain??"MODEL_REPLAY"};
        var ledger=new NativeFundedLedger(staleness){state=restored};
        ledger.ValidateFundingChargeState();
        ledger.ValidatePeakRecoveryState();
        ledger.ValidateStrictProtectionState();
        ledger.RebuildSettlementTotals();
        ledger.Reconcile();
        return ledger;
    }
    public static object ReceiveFacts(LedgerEvent[] events)
    {
        var uninterrupted=new NativeFundedLedger();var resumed=new NativeFundedLedger();var receipts=new List<LedgerSummary>();
        foreach(var e in events)
        {
            uninterrupted.Apply(e);resumed.Apply(e);resumed=Restore(resumed.Checkpoint());
            if(uninterrupted.Summary()!=resumed.Summary())throw new InvalidOperationException("NATIVE_LEDGER_RESTART_PARITY");
            var before=resumed.Summary();resumed.Apply(e);
            if(before!=resumed.Summary())throw new InvalidOperationException("NATIVE_LEDGER_IDEMPOTENCE");
            receipts.Add(uninterrupted.Summary());
        }
        return new {Summary=uninterrupted.Summary(),Trades=uninterrupted.ClosedFragments(),Receipts=receipts,
            RestartEveryEventMatched=true,DuplicatesIdempotent=true,ModelOrAllocationRerun=false,OrdersSubmitted=0,CloudActivated=false};
    }
}
