using System;
using System.Collections.Generic;
using System.Linq;

namespace Mxm.Core;

// A source adapter supplies verified broker evidence. The engine checks its
// causal availability and binds it to an exact position and exposure window.
public sealed record NativeAccruedFundingEvidence(string PositionId,string Symbol,
    int Side,decimal Units,long FromExclusive,long ThroughInclusive,long AvailableAt,
    decimal? ExactSignedEur,decimal? MaximumTotalDebitEur,string SourceSha256)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ScenarioId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ConditionalSignedEur { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? SourceAcquiredAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? EconomicOpenedAt {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? LedgerAmount => ExactSignedEur??ConditionalSignedEur;
}

public sealed record NativeFundingOfferEvidence(string Symbol,int Side,decimal Units,long AvailableAt,
    long EffectiveFrom,long NextScheduledManagementAt,long CoveredThrough,decimal MaximumDebitEur,
    string SourceSha256)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ScenarioId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PositionId {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? EconomicOpenedAt {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? CoveredFromExclusive {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ConditionalSignedEur {get;init;}
    // Explicit hypothetical future-only zero tariff, never a historical terms witness.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CurrentZeroTariffScenario {get;init;}
}

public sealed record NativeFundingExposure(string PositionId,string Symbol,int Side,
    decimal Units,long FromExclusive,decimal BookedSignedEur,bool ExactInLedger,
    decimal? AdditionalDebitCeilingEur,long? ClosedAt,string? EvidenceSha256)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? ExactObservedAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? EconomicOpenedAt {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ScenarioId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? SourceAcquiredAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string EvidenceClass => ScenarioId is not null && ExactInLedger ? "CONDITIONAL_SCENARIO" :
        ExactInLedger ? "SUPPORTED_LEDGER_AMOUNT" :
        AdditionalDebitCeilingEur.HasValue ? "SUPPORTED_DEBIT_CEILING" : "UNKNOWN_UNBOUNDED";
}

public sealed record NativeFundingCheckpoint(NativeFundingExposure[] Exposures,
    decimal PostedFinancingEur,decimal MaximumSampledFundingAdjustedDrawdown)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ScenarioId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseEconomicOpening {get;init;}
}

public sealed record NativeFundingCapital(decimal PostedFinancingEur,
    int OutstandingHeldWindows,int OutstandingClosedWindows,decimal? OutstandingDebitCeilingEur,
    decimal? DemonstrableEquityEur,decimal? HeldMarginEur,decimal PendingOpenMarginEur,
    decimal? DemonstrableFreeMarginEur,decimal? ReconciledClosedModelNetEur,
    decimal MaximumSampledFundingAdjustedDrawdown)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ScenarioId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ConditionalEquityEur { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ConditionalFreeMarginEur { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ConditionalClosedModelNetEur { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ConditionalUnmodeledDebitCeilingEur { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ScenarioSettledWindows { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? ResearchAdmissionEquityEur => ScenarioId is null ? DemonstrableEquityEur : ConditionalEquityEur;
}

internal sealed record NativeFundingOfferDiagnosis(string Reason,int SourceOffers,int IdentityMatches,int CausalMatches,
    int ValidProofMatches,int ManagementClockMatches,int ManagementCoverageMatches,int HorizonMatches,decimal? DebitEur)
{
    // Do not change the serialized historical diagnostic protocol.
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? SelectedSourceSha256 {get;init;}
}

public sealed record NativeOperationalFundingAuthority(decimal? Debit,string? ScenarioId,
    string AuthenticReason,string? ConditionalReason,string? SelectedSourceSha256,bool AuthenticConflict);

internal sealed record NativeObservedFundingRate(string Unit,decimal Long,decimal Short);

// Carries funding evidence and reserves. All actual cash changes are applied
// through FINANCING for active exposure and CLOSED_FUNDING_SETTLEMENT for
// an ended exposure, in the portfolio's one funded ledger.
internal sealed class NativePortfolioFunding
{
    static readonly IComparer<(string PositionId,long From)> ExposureOrder=
        Comparer<(string PositionId,long From)>.Create((a,b)=>
        {
            int c=StringComparer.Ordinal.Compare(a.PositionId,b.PositionId);
            return c==0?a.From.CompareTo(b.From):c;
        });
    readonly Dictionary<(string PositionId,long From),NativeFundingExposure> windows=new();
    readonly Dictionary<string,List<long>> positionWindows=new(StringComparer.Ordinal);
    readonly SortedSet<(string PositionId,long From)> needingEvidence=new(ExposureOrder);
    int exactWindows;
    // Observation only: the broker's position NET and equity already include
    // reported swap. Do not book the subtotal again or assign it to modeled
    // accounting windows.
    internal static decimal? BrokerReportedHeldSwap(IEnumerable<decimal?> values)
    {
        var roster=values.ToArray();
        return roster.All(x=>x.HasValue)?roster.Sum(x=>x!.Value):null;
    }
    decimal postedFinancingEur;
    decimal maximumSampledFundingAdjustedDrawdown;

    public string? ScenarioId {get;}
    readonly bool useEconomicOpening;
    public NativePortfolioFunding(NativeFundingCheckpoint? saved=null,string? scenarioId=null,bool useEconomicOpening=false)
    {
        this.useEconomicOpening=saved?.UseEconomicOpening??useEconomicOpening;
        ScenarioId=saved?.ScenarioId??scenarioId;
        if(ScenarioId is not null && !ValidHash(ScenarioId))
            throw new ArgumentException("FUNDING_SCENARIO_ID_MUST_BE_PROTOCOL_SHA256");
        if(saved is null)return;
        if(saved.Exposures.Any(w=>w.ScenarioId!=ScenarioId))
            throw new ArgumentException("FUNDING_SCENARIO_CHECKPOINT_MISMATCH");
        if(this.useEconomicOpening&&saved.Exposures.GroupBy(w=>w.PositionId,StringComparer.Ordinal).Any(g=>
            g.Any(w=>w.EconomicOpenedAt is not >0L||w.EconomicOpenedAt>w.FromExclusive)||
            g.Select(w=>w.EconomicOpenedAt).Distinct().Count()!=1))
            throw new ArgumentException("FUNDING_ORIGINAL_OPEN_CHECKPOINT");
        foreach(var window in saved.Exposures)
            AddWindow(window);
        postedFinancingEur=saved.PostedFinancingEur;
        maximumSampledFundingAdjustedDrawdown=saved.MaximumSampledFundingAdjustedDrawdown;
    }

    public NativeFundingCheckpoint Checkpoint()=>new(InExposureOrder().ToArray(),
        postedFinancingEur,maximumSampledFundingAdjustedDrawdown) {ScenarioId=ScenarioId,UseEconomicOpening=useEconomicOpening};

    IEnumerable<NativeFundingExposure> InExposureOrder()=>windows.Values
        .OrderBy(w=>w.PositionId,StringComparer.Ordinal).ThenBy(w=>w.FromExclusive);

    void AddWindow(NativeFundingExposure window)
    {
        var key=(window.PositionId,window.FromExclusive);
        windows.Add(key,window);
        if(!positionWindows.TryGetValue(window.PositionId,out var clocks))
            positionWindows.Add(window.PositionId,clocks=new());
        clocks.Add(window.FromExclusive);
        if(window.ExactInLedger)exactWindows++;
        if(window.ClosedAt is null||!window.ExactInLedger)needingEvidence.Add(key);
    }

    void UpdateWindow(NativeFundingExposure previous,NativeFundingExposure replacement)
    {
        var key=(previous.PositionId,previous.FromExclusive);
        windows[key]=replacement;
        if(previous.ExactInLedger!=replacement.ExactInLedger)exactWindows+=replacement.ExactInLedger?1:-1;
        if(replacement.ClosedAt is not null && replacement.ExactInLedger)needingEvidence.Remove(key);
    }

    IEnumerable<NativeFundingExposure> PositionWindows(string id)
        =>positionWindows.TryGetValue(id,out var clocks)?clocks.Select(at=>windows[(id,at)]):
            Array.Empty<NativeFundingExposure>();

    public NativeFundingExposure[] EvidenceWindows()=>needingEvidence.Select(key=>windows[key]).ToArray();

    public void ValidateHeldBinding(LedgerPosition[] held)
    {
        var active=windows.Values.Where(x=>x.ClosedAt is null).ToArray();
        if(active.Length!=held.Length || held.Any(p=>active.Count(w=>w.PositionId==p.Id &&
            w.Symbol==p.Symbol && w.Side==p.Side && w.Units==p.Units && w.FromExclusive>=p.EntryAt&&
            (!useEconomicOpening||w.EconomicOpenedAt==p.EntryAt))!=1))
            throw new ArgumentException("FUNDING_CHECKPOINT_HELD_EXPOSURE_MISMATCH");
    }

    static bool ValidHash(string value)=>value is {Length:64} && value.All(Uri.IsHexDigit);

    public void Validate(long at,NativeAccruedFundingEvidence[] evidence)
    {
        var seen=new HashSet<(string,long)>();
        foreach(var proof in evidence)
        {
            var key=(proof.PositionId,proof.FromExclusive);
            if(proof.ScenarioId!=ScenarioId || !seen.Add(key) || !windows.TryGetValue(key,out var window) ||
               window.Symbol!=proof.Symbol || window.Side!=proof.Side || window.Units!=proof.Units ||
               useEconomicOpening&&proof.EconomicOpenedAt!=window.EconomicOpenedAt ||
               proof.ThroughInclusive!= (window.ClosedAt??at) ||
               proof.ThroughInclusive<=proof.FromExclusive || proof.AvailableAt<=0 ||
               proof.AvailableAt>at || !ValidHash(proof.SourceSha256) ||
               ((proof.ExactSignedEur.HasValue?1:0)+(proof.ConditionalSignedEur.HasValue?1:0)+
                    (proof.MaximumTotalDebitEur.HasValue?1:0)!=1) ||
               (ScenarioId is null ? proof.ConditionalSignedEur.HasValue || proof.SourceAcquiredAt.HasValue :
                    proof.ExactSignedEur.HasValue || proof.SourceAcquiredAt is not >0L) ||
               proof.MaximumTotalDebitEur is <0m ||
               (proof.LedgerAmount.HasValue && proof.AvailableAt<proof.ThroughInclusive) ||
               (window.ClosedAt is not null && window.ExactInLedger &&
                proof.LedgerAmount!=window.BookedSignedEur))
                throw new ArgumentException("FUNDING_EVIDENCE_CLOCK_EXPOSURE_OR_AMOUNT");
        }
    }

    public void Observe(long at,NativeAccruedFundingEvidence[] evidence,
        Action<NativeFundingExposure,decimal,NativeAccruedFundingEvidence> post)
    {
        var byWindow=evidence.ToDictionary(p=>(p.PositionId,p.FromExclusive));
        foreach(var window in EvidenceWindows())
        {
            var key=(window.PositionId,window.FromExclusive);
            if(!byWindow.TryGetValue(key,out var proof))
            {
                if(window.ClosedAt is null)
                    UpdateWindow(window,window with {ExactInLedger=false,AdditionalDebitCeilingEur=null,EvidenceSha256=null});
                continue;
            }
            if(proof.LedgerAmount is decimal exact)
            {
                var delta=exact-window.BookedSignedEur;
                if(delta!=0m)
                {
                    decimal postedTotal=postedFinancingEur+delta;
                    post(window,delta,proof);
                    postedFinancingEur=postedTotal;
                }
                UpdateWindow(window,window with {BookedSignedEur=exact,ExactInLedger=true,
                    AdditionalDebitCeilingEur=0m,EvidenceSha256=proof.SourceSha256,ExactObservedAt=at,
                    SourceAcquiredAt=proof.SourceAcquiredAt});
                continue;
            }
            // The cap refers to total signed financing for this window. Any
            // amount already booked belongs to the same window and stays cash.
            decimal unused=Math.Max(0m,proof.MaximumTotalDebitEur!.Value+window.BookedSignedEur);
            UpdateWindow(window,window with {ExactInLedger=false,AdditionalDebitCeilingEur=unused,
                EvidenceSha256=proof.SourceSha256,SourceAcquiredAt=proof.SourceAcquiredAt});
        }
    }

    public void Open(string id,string symbol,int side,decimal units,long at)
        =>OpenWindow(id,symbol,side,units,at,useEconomicOpening?at:null);
    void OpenWindow(string id,string symbol,int side,decimal units,long at,long? opened)
        =>AddWindow(new(id,symbol,side,units,at,0m,true,0m,null,null) {ScenarioId=ScenarioId,EconomicOpenedAt=opened});

    public bool IsOutstanding(string id)=>PositionWindows(id).Any(x=>!x.ExactInLedger);

    public long? ClosedReconciliationAt(string id,long closedAt,long legacyKnowledgeAt)
    {
        var exposures=PositionWindows(id).ToArray();
        if(exposures.Any(w=>w.ClosedAt is null || !w.ExactInLedger))return null;
        long lastEvidence=exposures.Select(w=>w.ExactObservedAt??legacyKnowledgeAt).DefaultIfEmpty(closedAt).Max();
        return Math.Max(closedAt,lastEvidence);
    }

    public void Close(string id,decimal closedUnits,long at)
    {
        var w=PositionWindows(id).Single(x=>x.ClosedAt is null);
        if(at<=w.FromExclusive && w.ExactInLedger)
        {
            var key=(id,w.FromExclusive);
            windows.Remove(key);
            needingEvidence.Remove(key);
            positionWindows[id].Remove(w.FromExclusive);
            exactWindows--;
        }
        else UpdateWindow(w,w with {ClosedAt=at});
        decimal remaining=w.Units-closedUnits;
        if(remaining>0m)OpenWindow(id,w.Symbol,w.Side,remaining,at,w.EconomicOpenedAt);
    }

    public NativeFundingCapital Capital(LedgerSummary book,decimal pendingOpenMarginEur) =>
        Capital(book,pendingOpenMarginEur,updateObservedDrawdown:true);

    internal NativeFundingCapital Capital(LedgerSummary book,decimal pendingOpenMarginEur,bool updateObservedDrawdown)
    {
        var unresolved=needingEvidence.Select(key=>windows[key]).Where(x=>!x.ExactInLedger).ToArray();
        int settledExposure=unresolved.Count(x=>x.ClosedAt.HasValue);
        decimal? debitCeiling=unresolved.Any(x=>x.AdditionalDebitCeilingEur is null)?
            null:unresolved.Sum(x=>x.AdditionalDebitCeilingEur!.Value);
        decimal? equity=book.LiquidationEquityEur-debitCeiling;
        if(updateObservedDrawdown && equity is decimal floor)
            maximumSampledFundingAdjustedDrawdown=Math.Max(maximumSampledFundingAdjustedDrawdown,
                1m-floor/book.ObservedPeakEur);
        return new(postedFinancingEur,unresolved.Length-settledExposure,settledExposure,ScenarioId is null?debitCeiling:null,
            ScenarioId is null?equity:null,book.UsedMarginEur,pendingOpenMarginEur,
            ScenarioId is null?equity-book.UsedMarginEur-pendingOpenMarginEur:null,
            ScenarioId is null&&settledExposure==0?book.ClosedNetEur:null,
            Math.Max(book.MaximumSampledDrawdown,maximumSampledFundingAdjustedDrawdown))
            {
                ScenarioId=ScenarioId,
                ConditionalEquityEur=ScenarioId is null?null:equity,
                ConditionalFreeMarginEur=ScenarioId is null?null:equity-book.UsedMarginEur-pendingOpenMarginEur,
                ConditionalClosedModelNetEur=ScenarioId is not null&&settledExposure==0?book.ClosedNetEur:null,
                ConditionalUnmodeledDebitCeilingEur=ScenarioId is null?null:debitCeiling,
                ScenarioSettledWindows=ScenarioId is null?null:exactWindows
            };
    }

    public static decimal? OfferDebit(Ucp1MarketFrame market,int side,decimal units,long at,string? scenarioId=null,
        long minimumCoveredThrough=0)
        =>DiagnoseOffer(market,side,units,at,scenarioId,minimumCoveredThrough).DebitEur;

    internal static decimal? EconomicOfferDebit(Ucp1MarketFrame market,int side,decimal units,long at,string? scenarioId,
        long minimumCoveredThrough,string? positionId,long opened)
        =>DiagnoseEconomicOffer(market,side,units,at,scenarioId,minimumCoveredThrough,positionId,opened).DebitEur;

    // Operational source authority: genuine evidence first; a current-tariff
    // scenario is a separate fallback, never an authentic debit or settlement.
    internal static NativeOperationalFundingAuthority OperationalOfferDebit(Ucp1MarketFrame market,
        int side,decimal units,long at,long through,string? positionId=null,long? opened=null)
    {
        NativeFundingOfferDiagnosis Diagnose(string? scenario)
        {
            // Distinguish an absent domain from unrelated identities.
            var scoped=market with{FundingOffers=(market.FundingOffers??Array.Empty<NativeFundingOfferEvidence>())
                .Where(f=>f.ScenarioId==scenario).ToArray()};
            if(positionId is not null&&opened is long original)
            {
                // A position-bound, currently applicable row cannot silently
                // masquerade as an untyped offer or another opening identity.
                if(scoped.FundingOffers.Any(f=>f.PositionId==positionId&&f.Symbol==market.Symbol&&
                    f.Side==side&&f.Units==units&&f.AvailableAt>0&&f.AvailableAt<=at&&
                    f.EffectiveFrom>0&&f.EffectiveFrom<=at&&f.CoveredThrough>=Math.Max(at+300000L,through)&&
                    (!f.CoveredFromExclusive.HasValue||f.CoveredFromExclusive==at)&&
                    (!f.CoveredFromExclusive.HasValue||f.EconomicOpenedAt!=original)))
                    return new("INVALID_OFFER_DOMAIN",scoped.FundingOffers.Length,0,0,0,0,0,0,null);
                return DiagnoseEconomicOffer(scoped,side,units,at,scenario,through,positionId,original);
            }
            if(positionId is null&&!opened.HasValue)return DiagnoseOffer(scoped,side,units,at,scenario,through);
            return new("INVALID_REQUEST_IDENTITY",0,0,0,0,0,0,0,null);
        }
        var actual=Diagnose(null);
        if(actual.DebitEur.HasValue)return new(actual.DebitEur,null,actual.Reason,null,actual.SelectedSourceSha256,false);
        // Missing or insufficient support permits an explicitly conditional
        // alternative. Invalid or ambiguous authentic evidence does not.
        bool fallback=actual.Reason is "NO_SOURCE_OFFER" or "IDENTITY_MISMATCH" or "AVAILABILITY_OR_EFFECTIVITY"
            or "REQUESTED_HORIZON_NOT_COVERED" or "NEXT_MANAGEMENT_NOT_COVERED";
        if(!fallback)return new(null,null,actual.Reason,null,null,true);
        if(market.NativeCurrentFundingScenarioId is not { } scenario)
            return new(null,null,actual.Reason,null,null,false);
        var conditional=Diagnose(scenario);
        return new(conditional.DebitEur,conditional.DebitEur.HasValue?scenario:null,
            actual.Reason,conditional.Reason,conditional.SelectedSourceSha256,false);
    }

    internal static NativeFundingOfferDiagnosis DiagnoseOffer(Ucp1MarketFrame market,int side,decimal units,long at,
        string? scenarioId=null,long minimumCoveredThrough=0)
    {
        // Auto-dispatch is only for new entry. Position-bound rows and
        // causally unavailable rows cannot select the domain of this query.
        var all=market.FundingOffers??Array.Empty<NativeFundingOfferEvidence>();
        var relevant=all.Where(f=>f.Symbol==market.Symbol&&f.Side==side&&f.Units==units&&f.ScenarioId==scenarioId&&f.PositionId is null).ToArray();
        bool Legacy(NativeFundingOfferEvidence f)=>!f.CoveredFromExclusive.HasValue&&!f.EconomicOpenedAt.HasValue;
        bool Typed(NativeFundingOfferEvidence f)=>f.CoveredFromExclusive.HasValue&&f.EconomicOpenedAt.HasValue;
        bool Applicable(NativeFundingOfferEvidence f)=>f.AvailableAt>0&&f.AvailableAt<=at&&f.EffectiveFrom>0&&f.EffectiveFrom<=at&&
            (!f.CoveredFromExclusive.HasValue||f.CoveredFromExclusive==at)&&(!f.EconomicOpenedAt.HasValue||f.EconomicOpenedAt==at);
        var visible=relevant.Where(Applicable).ToArray();
        if(visible.Any(f=>!Legacy(f)&&!Typed(f)&&f.CoveredThrough>=Math.Max(at+300_000L,minimumCoveredThrough)))
            return new("INVALID_OFFER_DOMAIN",all.Length,0,0,0,0,0,0,null);
        // Ambiguity is between two eligible domains for the SAME request,
        // not between expired, insufficient, malformed or unrelated offers.
        var legacy=EvaluateOffer(market,side,units,at,scenarioId,minimumCoveredThrough,false,null,at);
        var typed=EvaluateOffer(market,side,units,at,scenarioId,minimumCoveredThrough,true,null,at);
        if(legacy.HorizonMatches>0&&typed.HorizonMatches>0)
            return new("MIXED_OFFER_DOMAINS",all.Length,0,0,0,0,0,0,null);
        if(legacy.HorizonMatches>0)return legacy;
        if(typed.HorizonMatches>0)return typed;
        // Diagnostic fallback only (no debit can be supported). Preserve
        // causal attrition reason for a homogeneous identity, never use a
        // future row to reject an already eligible offer.
        if(visible.Any(Typed)&&visible.Any(Legacy))
            return new("NO_ELIGIBLE_OFFER_DOMAIN",all.Length,legacy.IdentityMatches+typed.IdentityMatches,
                legacy.CausalMatches+typed.CausalMatches,legacy.ValidProofMatches+typed.ValidProofMatches,
                legacy.ManagementClockMatches+typed.ManagementClockMatches,legacy.ManagementCoverageMatches+typed.ManagementCoverageMatches,0,null);
        if(visible.Any(Typed))return typed;
        if(visible.Any(Legacy))return legacy;
        int identity=legacy.IdentityMatches+typed.IdentityMatches;
        return new(all.Length==0?"NO_SOURCE_OFFER":identity==0?"IDENTITY_MISMATCH":"AVAILABILITY_OR_EFFECTIVITY",
            all.Length,identity,0,0,0,0,0,null);
    }

    internal static NativeFundingOfferDiagnosis DiagnoseEconomicOffer(Ucp1MarketFrame market,int side,decimal units,long at,
        string? scenarioId,long minimumCoveredThrough,string? positionId,long opened)
        =>EvaluateOffer(market,side,units,at,scenarioId,minimumCoveredThrough,true,positionId,opened);

    // One eligibility and selection implementation for debit and diagnosis.
    // The historical untyped path retains its original all-horizon uniqueness
    // rule. Typed offers require the unique shortest adequate horizon.
    // Attrition counts describe the complete eligible roster, not just ties
    // at the selected horizon. No source offer means upstream cause unknown.
    static NativeFundingOfferDiagnosis EvaluateOffer(Ucp1MarketFrame market,int side,decimal units,long at,
        string? scenarioId,long minimumCoveredThrough,bool typed,string? positionId,long opened)
    {
        var all=market.FundingOffers??Array.Empty<NativeFundingOfferEvidence>();
        int identity=0,causal=0,proof=0,next=0,covered=0,horizon=0,ties=0;
        NativeFundingOfferEvidence? selected=null;
        foreach(var f in all)
        {
            if(f.Symbol!=market.Symbol||f.Side!=side||f.Units!=units||f.ScenarioId!=scenarioId||
                (typed?(f.PositionId!=positionId||f.EconomicOpenedAt!=opened||f.CoveredFromExclusive!=at):
                       (f.PositionId is not null||f.CoveredFromExclusive.HasValue||f.EconomicOpenedAt.HasValue)))continue;
            identity++;
            bool currentZero=f.CurrentZeroTariffScenario&&typed&&scenarioId is not null&&
                f.AvailableAt==at&&f.EffectiveFrom==at&&f.MaximumDebitEur==0m&&f.ConditionalSignedEur==0m;
            if(f.CurrentZeroTariffScenario&&!currentZero)continue;
            if(f.AvailableAt<=0||f.AvailableAt>at||f.EffectiveFrom<=0||
                f.EffectiveFrom>(currentZero?at:typed?opened:at))continue;
            causal++;
            if(f.MaximumDebitEur<0m||!ValidHash(f.SourceSha256))continue;
            proof++;
            if(typed?f.NextScheduledManagementAt<=at:f.NextScheduledManagementAt<at+300_000L)continue;
            next++;
            if(f.CoveredThrough<f.NextScheduledManagementAt||(typed&&f.CoveredThrough<at+300_000L))continue;
            covered++;
            if(f.CoveredThrough<minimumCoveredThrough)continue;
            horizon++;
            if(!typed){selected=f;ties++;continue;}
            if(selected is null||f.CoveredThrough<selected.CoveredThrough){selected=f;ties=1;}
            else if(f.CoveredThrough==selected.CoveredThrough)ties++;
        }
        string reason=all.Length==0?"NO_SOURCE_OFFER":identity==0?"IDENTITY_MISMATCH":
            causal==0?"AVAILABILITY_OR_EFFECTIVITY":proof==0?"AMOUNT_OR_EVIDENCE_INVALID":
            next==0?"NEXT_MANAGEMENT_CLOCK_INVALID":covered==0?"NEXT_MANAGEMENT_NOT_COVERED":
            horizon==0?"REQUESTED_HORIZON_NOT_COVERED":ties!=1?"NONUNIQUE":"SUPPORTED";
        return new(reason,all.Length,identity,causal,proof,next,covered,horizon,
            ties==1?selected!.MaximumDebitEur:null){SelectedSourceSha256=ties==1?selected!.SourceSha256:null};
    }

    // Normalize the observed quote of a rate, without assigning a period of
    // effectiveness or creating an offer. Percent rates still need the
    // original rollover bid, charge calendar, conversion and deposit rounding.
    internal static NativeObservedFundingRate? InterpretObservedPoint(int? kind,decimal? longRate,
        decimal? shortRate,int? pipPosition,int? digits)
    {
        if(longRate is not decimal buy || shortRate is not decimal sell)return null;
        if(kind==1)return new("ANNUAL_PERCENT_OF_NOTIONAL",buy,sell);
        int? position=kind switch {0=>pipPosition,2=>digits,_=>null};
        if(position is not (>=0 and <=18))return null;
        decimal one=NativeBrokerContractCosts.Pip(position.Value);
        return new("QUOTE_CURRENCY_PER_UNIT_PER_ROLLOVER",buy*one,sell*one);
    }
}
