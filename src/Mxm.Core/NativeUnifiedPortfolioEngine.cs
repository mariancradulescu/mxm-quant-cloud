using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mxm.Core;

// UCP1 authoritative C# COMPLETE policy: one model ledger/account/allocator
// per predeclared policy. Replay and observation-only Cloud both invoke Advance.
// Historical source quotes are modeled observations, NEVER broker deal receipts.
public sealed record Ucp1MarketFrame(
    string Symbol,LedgerQuote Quote,NativeObservedContractTerms Contract,
    NativeClosedMarketBar[] M5,NativeClosedMarketBar[] M15,
    decimal SlippagePerSideQuote,string PriceEvidenceClass,NativeIntegratedMarket? Integrated=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeBarContext? ClosedBars { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeBarWindow[]? EconomicTransitionWindows { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeBarWindow? ExtendedFamilyBarrierHistory { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeRecoveryForecast? RecoveryForecast { get; init; }
    public NativeRidgeEconomicForecast[]? RecoveryRidge { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeFundingOfferEvidence[]? FundingOffers { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? NativeCurrentFundingScenarioId {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeEurMarginObservation[]? EurMargins { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? OfficialAssetClass { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool EurDatedMarginScenario { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool EurNativeClock { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? EurTickSize { get; init; }
}
public sealed record Ucp1BrokerFrame(BrokerIdentitySnapshot Identity,
    decimal? AccountCashEur,string AccountType);
public sealed record Ucp1Frame(long At,Ucp1MarketFrame[] Markets,
    Ucp1BrokerFrame? Broker=null,decimal? IntermarketBreadth=null)
{
    // Informational price series need no invented executable quote or volume.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeSourceSeries[]? ContextualH1Sources { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeTimeframeSourceSeries[]? InformationalTimeframes { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeAccruedFundingEvidence[]? FundingEvidence { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Ucp1ProtectionObservation? Protection { get; init; }
    // Conditional holding valuations cannot fill, trigger or generate signals.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LedgerQuote[]? ConditionalHoldingValuations { get; init; }
    internal Ucp1DecisionSignal? OpportunityToObserve { get; init; }
    internal bool ObservationEpisodeOnly { get; init; }
}
public sealed record Ucp1DecisionSignal(string Symbol,string Family,int Side,
    decimal Atr,decimal Equilibrium,decimal ExpectedMove,long LastCompletedM5At)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeIntegratedCandidate? GeneralGeometry { get; init; }
}
public sealed record Ucp1Episode(string PositionId,string Symbol,string Family,
    int Side,long OpenAt,long CloseAt,decimal Units,decimal NetEur,
    decimal GrossEur,decimal EntryRiskEur,decimal? R,
    decimal SampledMfeEur,decimal SampledMaeEur,string ExitReason,
    bool CrossedUnknownHistory)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeIntegratedEpisode? Integrated { get; init; }
    // Prospective CPE1: one economic episode, fully financed model or censored.
    public NativeJointOpportunityEpisodeEvidence? EconomicEvidence { get; init; }
    public NativeJointOpportunityEntry? EconomicEntry { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeEurDecisionContext? EurContext { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Ucp1StopExecution? StopExecution { get; init; }
}
public sealed record Ucp1ReconciledEpisode(string PositionId,long AvailableAt,
    NativeJointOpportunityEpisodeEvidence Evidence);
public sealed record Ucp1CurvePoint(long At,decimal CashEur,decimal? EquityEur,
    decimal? UsedMarginEur,int Held,int Pending,int Completed)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? PlannedAggregateRiskEur { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeFundingCapital? FundingCapital { get; init; }
}
public sealed record Ucp1Checkpoint(string Version,string Policy,string Session,
    string BrokerSession,string BrokerBinding,Dictionary<string,Ucp1Plan> Plans,
    Dictionary<string,long> LastSignalBar,long LastAt,long Sequence,
    int Proposed,int Admitted,int OpenFills,int ExpiredOpens,
    int ExpiredCloses,int CloseRequests,int Rejections,
    int SourceUnknownClocks,int GapExposures,
    Dictionary<string,int> Reasons,LedgerEvent[] Events,
    Ucp1Episode[] Trips,Ucp1CurvePoint[] Curve,
    string LastBrokerEvidence,Scp1ScoreModel? Scp1Model=null,
    Scp1ChoiceReceipt[]? Scp1Choices=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeIntegratedCalibrationState? IntegratedCalibration=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeCompleteModels? CompleteModels=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeCompleteProbe? CompleteProbe=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeStructuralModels? StructuralModels { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeFundedActionModel? FundedActionModel { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeFundedActionReceipt[]? FundedActions { get; init; }
    // The financial session and event chain remain authoritative in research forks.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ResearchFork { get; init; }
    // CPE1 only: persistent UNKNOWN historical swap liability, not zero debt.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Cpe1UnreconciledFunding { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeFundingCheckpoint? AccruedFunding { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeEurCalibration? EurCalibration { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeEurDevelopmentProfile? EurDevelopmentProfile { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeResearchInterruptionSchedule? ResearchInterruptions { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeOriginalDecisionReceipt[]? OriginalDecisions { get; init; }
    [System.Text.Json.Serialization.JsonConverter(typeof(NativeHistoricalCheckpointJson.CheckpointStringConverter))]
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginalDecisionArchive { get; init; }
}
public sealed record Scp1ChoiceReceipt(long At,string Symbol,string Family,int Side,
    decimal? ConditionalExpectedNetEur,decimal? AdverseLowerNetEur,
    double? FavorableProbability,string ModelMethod,string Decision);
public sealed record Ucp1Plan(string Id,string Symbol,string Family,int Side,
    decimal Atr,decimal Equilibrium,[property: System.Text.Json.Serialization.JsonRequired] decimal RiskEur,
    decimal Stop,decimal Extreme,long OpenAt,decimal Entry,
    decimal Units,decimal MfeEur,decimal MaeEur,long LastObservedAt,
    bool CrossedUnknownHistory,NativeIntegratedPlan? Integrated=null)
{
    // Saved inside the already existing Ucp1Checkpoint.Plans, not a parallel book.
    public NativeJointOpportunityEntry? EconomicEntry { get; init; }
    public NativeJointOpportunityMark[] EconomicMarks { get; init; }=Array.Empty<NativeJointOpportunityMark>();
    public bool FinancingUnknown { get; init; }
    public decimal BookedFinancingEur { get; init; }
    public long LastEconomicM15 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeEurDecisionContext? EurContext { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Ucp1StopTrigger? NativeStop { get; init; }
}
public sealed record Ucp1FrameResult(string Policy,long At,
    LedgerSummary ModelBook,int Proposed,int Admitted,int OpenFills,
    int CloseFills,int Pending,int Held,string BrokerStatus,
    string ModelEventChain,bool OrdersSubmitted=false,bool CloudActivated=false)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeFundingCapital? FundingCapital { get; init; }
}

public static class Ucp1CausalSignals
{
    public static Ucp1DecisionSignal[] Describe(Ucp1MarketFrame m,long at)
        =>Describe(m.Symbol,m.M5,m.M15,at);

    internal static Ucp1DecisionSignal[] Describe(string symbol,NativeClosedMarketBar[] m5,
        NativeClosedMarketBar[] m15,long at)
    {
        var x=(m5??Array.Empty<NativeClosedMarketBar>())
            .Where(p=>p.CloseAt<at).TakeLast(5).ToArray();
        var z=(m15??Array.Empty<NativeClosedMarketBar>())
            .Where(p=>p.CloseAt<at).TakeLast(3).ToArray();
        if(x.Length!=5||z.Length!=3 ||
           x.Any(t=>t.Open<=0 ||t.Close<=0||t.High<t.Low||
               t.CloseAt-t.OpenAt!=300000) ||
           z.Any(t=>t.Open<=0||t.Close<=0||
               t.CloseAt-t.OpenAt!=900000) ||
           x.Zip(x.Skip(1)).Any(p=>p.First.CloseAt!=p.Second.OpenAt) ||
           z.Zip(z.Skip(1)).Any(p=>p.First.CloseAt!=p.Second.OpenAt) ||
           at-x[^1].CloseAt>300000 ||
           at-z[^1].CloseAt>900000)
            return Array.Empty<Ucp1DecisionSignal>();
        decimal atr=0;
        for(int i=1;i<x.Length;i++)
            atr+=Math.Max(x[i].High-x[i].Low,
                Math.Max(Math.Abs(x[i].High-x[i-1].Close),
                         Math.Abs(x[i].Low-x[i-1].Close)));
        atr/=4m;
        if(atr<=0)return Array.Empty<Ucp1DecisionSignal>();
        decimal slope15=z[^1].Close-z[^2].Close;
        decimal priorHigh=x.Take(4).Max(p=>p.High);
        decimal priorLow=x.Take(4).Min(p=>p.Low);
        var list=new List<Ucp1DecisionSignal>();
        if(x[^1].Close>priorHigh && slope15>0)
            list.Add(new(symbol,"RANGE_TRANSITION",1,atr,
                z.Average(p=>p.Close),Math.Max(atr,x[^1].Close-priorLow),
                x[^1].CloseAt));
        else if(x[^1].Close<priorLow && slope15<0)
            list.Add(new(symbol,"RANGE_TRANSITION",-1,atr,
                z.Average(p=>p.Close),Math.Max(atr,priorHigh-x[^1].Close),
                x[^1].CloseAt));
        // Prior 3-bar directional displacement followed by first opposite
        // completed 5m bar; 15m slope still points toward prior extreme.
        decimal priorMove=x[^2].Close-x[0].Close;
        decimal repair=x[^1].Close-x[^2].Close;
        if(priorMove>atr && repair<0 && slope15>0)
            list.Add(new(symbol,"EQUILIBRIUM_REPAIR",-1,atr,
                z.Average(p=>p.Close),Math.Max(atr,Math.Abs(priorMove)),
                x[^1].CloseAt));
        else if(priorMove< -atr && repair>0 && slope15<0)
            list.Add(new(symbol,"EQUILIBRIUM_REPAIR",1,atr,
                z.Average(p=>p.Close),Math.Max(atr,Math.Abs(priorMove)),
                x[^1].CloseAt));
        return list.ToArray();
    }
}

// All model SOURCE and broker observation events are read-only or simulated.
// This class does not import cTrader Robot or expose any trade action.
public sealed partial class NativeUnifiedPortfolioEngine
{
    const string Version="UCP1_UNIFIED_CSHARP_COMPLETE_POLICY_V1";
    const long ResponseWindow=120000L;
    const long Latency=100L;
    readonly string policy;
    readonly Scp1ScoreModel? scoreModel;
    readonly NativeIntegratedBarrierCalibration? integratedCalibration;
    readonly NativeCompleteModels? completeModels;
    readonly NativeCompleteProbe? completeProbe;
    bool IsEurRank => policy is EurRank or EurContextRank or EurGeneralSelect or EurGeneralPooled;
    bool OwnerEur => IsEurRank || policy is EurFirst or EurCash or EurGeneralProbe or EurGeneralCash;
    bool Cpe1 => OwnerEur || policy is "CPE1_ECONOMIC" or "CPE1_SIMPLE" or "CPE1_CASH";
    bool Cpe1Economic => policy=="CPE1_ECONOMIC";
    bool CompletePolicy => NativeCompletePolicy.IsPolicy(policy);
    bool StructuralPolicy => NativeStructuralOpportunity.IsPolicy(policy);
    bool ExecutableBracketTerms => CompletePolicy || StructuralPolicy;
    bool CoherentIntegrated => integratedCalibration is not null || ExecutableBracketTerms;
    readonly NativeStructuralModels? structuralModels;
    NativeFundedActionModel? fundedActionModel;
    readonly List<NativeFundedActionReceipt> fundedActions = new();
    bool AdverseCompletePolicy => policy.EndsWith("_ADVERSE",StringComparison.Ordinal);
    readonly List<Scp1ChoiceReceipt> scoredChoices=new();
    readonly NativeFundedSession model;
    readonly NativeFundedSession broker;
    readonly Dictionary<string,Ucp1Plan> plans=new(StringComparer.Ordinal);
    readonly ResearchPlanOrder? researchPlanOrder;

    IEnumerable<Ucp1Plan> PlanValues=>researchPlanOrder?.Values(plans)??plans.Values;

    void AddPlan(string id,Ucp1Plan plan)
    {
        plans.Add(id,plan);
        researchPlanOrder?.Add(id);
    }

    void RemovePlan(string id)
    {
        if(plans.Remove(id))researchPlanOrder?.Remove(id);
    }
    readonly Dictionary<string,long> lastSignalBar=new(StringComparer.Ordinal);
    readonly Dictionary<string,int> reasons=new(StringComparer.Ordinal);
    readonly NativeLosslessResearchTrace<LedgerEvent> facts=new();
    readonly List<Ucp1Episode> trips=new();
    readonly NativeLosslessResearchTrace<Ucp1CurvePoint> curve=new();
    readonly bool researchFork;
    readonly NativePortfolioFunding? fundingReserves;
    readonly NativeEurDevelopmentProfile? eurDevelopmentProfile;
    bool cpe1UnreconciledFunding;
    long previousClock=-1,seq;
    int proposed,admitted,openFills,expiredOpens,expiredCloses,
        closeRequests,rejections,sourceUnknownClocks,gapExposures;
    string lastBrokerEvidence="NO_BROKER_FACT_REPLAY_ONLY";
    public NativeUnifiedPortfolioEngine(string policy,string brokerBinding="",
        Scp1ScoreModel? scoredModel=null,NativeCompleteModels? models=null,NativeCompleteProbe? probe=null,
        NativeStructuralModels? closedContextModels=null, NativeFundedActionModel? actionModel=null,
        bool reserveAccruedFunding=false,string? fundingScenarioId=null,
        NativeEurDevelopmentProfile? eurDevelopmentProfile=null)
    {
        if(policy is not ("JOINT" or "TRANSITION_ONLY" or "REPAIR_ONLY" or
                          "LONG" or "SHORT" or "CASH" or
                          "CPE1_ECONOMIC" or "CPE1_SIMPLE" or "CPE1_CASH" or EurFirst or EurRank or EurContextRank or EurCash or
                          EurGeneralProbe or EurGeneralSelect or EurGeneralPooled or EurGeneralCash or
                          "SCP1_FIRST" or "SCP1_SCORE" or
                          "SCP1_MARGINAL" or "SCP1_ABSTAIN" or
                          "SCP1_LONG" or "SCP1_SHORT" or "SCP1_CASH" or
                          "FCP1_FIRST" or "FCP1_SCORE" or "FCP1_RIDGE" or
                          "FCP1_MARGINAL" or "FCP1_ABSTAIN" or
                          "FCP1_LONG" or "FCP1_SHORT" or "FCP1_CASH") &&
           !NativeIntegratedEconomicPolicy.IsPolicy(policy))
            throw new ArgumentException("UCP1_UNDECLARED_COMPLETE_POLICY");
        this.policy=policy;
        VerifyEurDevelopmentProfile(eurDevelopmentProfile);
        if(eurDevelopmentProfile?.UseStandaloneEconomicProtection==true&&(fundingScenarioId is null||policy is not (EurGeneralProbe or EurGeneralCash)))
            throw new ArgumentException("EUR_STANDALONE_PROTECTION_REPLAY_ONLY");
        this.eurDevelopmentProfile=eurDevelopmentProfile;
        if(reserveAccruedFunding&&!Cpe1)throw new ArgumentException("FUNDING_RESERVES_REQUIRE_CPE1_LIFECYCLE");
        if(fundingScenarioId is not null && (!OwnerEur||!string.IsNullOrWhiteSpace(brokerBinding)))
            throw new ArgumentException("FUNDING_SCENARIO_REPLAY_ONLY");
        if(reserveAccruedFunding||OwnerEur)fundingReserves=new(scenarioId:fundingScenarioId,useEconomicOpening:eurDevelopmentProfile?.UseEconomicFundingIdentity==true);
        if(fundingScenarioId is not null)researchPlanOrder=new(plans.Keys);
        completeModels=models;
        completeProbe=probe;
        structuralModels=closedContextModels;
        fundedActionModel=actionModel;
        fundedActionModel?.Validate();
        if (fundedActionModel is not null && fundedActionModel.Adverse != AdverseCompletePolicy)
            throw new ArgumentException("FUNDED_ACTION_MODEL_FRICTION_MISMATCH");
        if(NativeIntegratedLifecycle.IsPolicy(policy))integratedCalibration=new();
        if((policy.StartsWith("SCP1_",StringComparison.Ordinal) ||
            policy.StartsWith("FCP1_",StringComparison.Ordinal)) &&
           (scoredModel is null || scoredModel.Version!=NativeScp1EconomicScorer.Version))
            throw new ArgumentException("SCP1_FROZEN_SCORE_SNAPSHOT_REQUIRED");
        scoreModel=scoredModel;
        model=new NativeFundedSession("UCP1_MODEL_EUR300_"+policy);
        broker=new NativeFundedSession(string.IsNullOrWhiteSpace(brokerBinding)?
            "UCP1_BROKER_READ_ONLY_"+policy:brokerBinding);
    }
    private NativeUnifiedPortfolioEngine(Ucp1Checkpoint s,EurPairedCalibrationState[]? pairedCalibration=null,
        ResearchPlanSlots? planSlots=null,
        NativeLosslessResearchTrace<LedgerEvent>.Snapshot? compactFacts=null,
        NativeLosslessResearchTrace<Ucp1CurvePoint>.Snapshot? compactCurve=null,
        NativeOriginalDecisionMemory.Archive? originalMemory=null)
    {
        researchFork=s.ResearchFork;
        if((compactFacts is null)!=(compactCurve is null)||compactFacts is not null&&
            (s.Events.Length!=0||s.Curve.Length!=0||researchFork||s.Policy is not (EurGeneralProbe or EurGeneralSelect or EurGeneralCash)||s.AccruedFunding?.ScenarioId is null))
            throw new ArgumentException("EUR_COMPACT_CHECKPOINT_BINDING");
        if(s.Version!=Version)throw new ArgumentException("UCP1_CHECKPOINT_VERSION");
        policy=s.Policy;
        VerifyEurDevelopmentProfile(s.EurDevelopmentProfile);
        if(s.EurDevelopmentProfile?.UseStandaloneEconomicProtection==true&&(s.AccruedFunding?.ScenarioId is null||policy is not (EurGeneralProbe or EurGeneralCash)))
            throw new ArgumentException("EUR_STANDALONE_PROTECTION_REPLAY_ONLY");
        eurDevelopmentProfile=s.EurDevelopmentProfile;
        researchInterruptions=s.ResearchInterruptions;
        researchInterruptions?.Validate();
        if(researchInterruptions is not null&&s.AccruedFunding?.ScenarioId is null)throw new ArgumentException("RESEARCH_INTERRUPTION_RESTORE_DOMAIN");
        if(s.AccruedFunding is not null)
        {
            if(!Cpe1)throw new ArgumentException("FUNDING_RESERVES_REQUIRE_CPE1_LIFECYCLE");
            if(s.AccruedFunding.UseEconomicOpening!=(s.EurDevelopmentProfile?.UseEconomicFundingIdentity==true))
                throw new ArgumentException("FUNDING_OPEN_IDENTITY_PROFILE_MISMATCH");
            fundingReserves=new(s.AccruedFunding);
            if(fundingReserves.ScenarioId is not null && !OwnerEur)throw new ArgumentException("FUNDING_SCENARIO_REPLAY_ONLY");
        }
        else if(OwnerEur)throw new ArgumentException("EUR_FUNDING_CHECKPOINT_REQUIRED");
        completeModels=s.CompleteModels;
        completeProbe=s.CompleteProbe;
        structuralModels=s.StructuralModels;
        fundedActionModel=s.FundedActionModel;
        fundedActionModel?.Validate();
        if (fundedActionModel is not null && fundedActionModel.Adverse != AdverseCompletePolicy)
            throw new ArgumentException("FUNDED_ACTION_MODEL_FRICTION_MISMATCH");
        if(s.FundedActions is not null) fundedActions.AddRange(s.FundedActions);
        if(NativeIntegratedLifecycle.IsPolicy(policy))
            integratedCalibration=new(s.IntegratedCalibration??
                throw new ArgumentException("INTEGRATED_CALIBRATION_CHECKPOINT_MISSING"));
        scoreModel=s.Scp1Model;
        if(s.Scp1Choices is not null)scoredChoices.AddRange(s.Scp1Choices);
        model=NativeFundedSession.Restore(s.Session,"UCP1_MODEL_EUR300_"+policy);
        fundingReserves?.ValidateHeldBinding(model.Ledger.PositionSnapshot());
        if(compactFacts is not null)facts.RestoreCompressed(compactFacts);
        if(compactCurve is not null)curve.RestoreCompressed(compactCurve);
        if(fundingReserves is not null)model.Ledger.RecoverFundingDirections(compactFacts is null?s.Events:facts);
        broker=NativeFundedSession.Restore(s.BrokerSession,s.BrokerBinding);
        foreach(var p in s.Plans)plans.Add(p.Key,p.Value);
        // Reject inconsistent CPE1 checkpoints before exposing a runnable
        // model. Valid pending CLOSE/REDUCE still binds to the HELD position.
        // Never reconstruct missing economic risk from zero or market prices.
        if(Cpe1&&!NativePendingCapitalGate.ValidReservations(
            Cpe1Commitments(false),Cpe1Commitments(true)))
            throw new ArgumentException("CPE1_RESTORED_RESERVATION_IDENTITY");
        if(FundingScenarioId is not null)researchPlanOrder=new(plans.Keys,planSlots);
        foreach(var p in s.LastSignalBar)lastSignalBar.Add(p.Key,p.Value);
        foreach(var p in s.Reasons)reasons.Add(p.Key,p.Value);
        if(compactFacts is null)facts.AddRange(s.Events);
        trips.AddRange(s.Trips);
        if(compactCurve is null)curve.AddRange(s.Curve);
        cpe1UnreconciledFunding=s.Cpe1UnreconciledFunding;
        if(s.EurCalibration is { } calibration)RestoreEurCalibration(calibration,pairedCalibration);
        previousClock=s.LastAt;seq=s.Sequence;
        RestoreOriginalDecisions(s.OriginalDecisions,s.OriginalDecisionArchive,s.LastAt,originalMemory);
        if(Cpe1)
            foreach(var trip in trips)RememberCpe1Episode(trip,previousClock);
        if(originalDecisionMemory.IsCompacted&&eurDevelopmentProfile?.OriginalDecisionFeedback?.UseReconciledMonetaryWithIncompletePath!=true)
            foreach(var trip in trips.Where(x=>x.CrossedUnknownHistory))
                originalDecisionMemory.ReleaseEpisode(OriginalBookDomain,trip.PositionId);
        proposed=s.Proposed;admitted=s.Admitted;openFills=s.OpenFills;
        expiredOpens=s.ExpiredOpens;expiredCloses=s.ExpiredCloses;
        closeRequests=s.CloseRequests;rejections=s.Rejections;
        sourceUnknownClocks=s.SourceUnknownClocks;gapExposures=s.GapExposures;
        lastBrokerEvidence=s.LastBrokerEvidence;
    }
    public static NativeUnifiedPortfolioEngine Restore(string checkpoint)
        =>new(JsonSerializer.Deserialize<Ucp1Checkpoint>(checkpoint)
             ??throw new ArgumentException("UCP1_MISSING_CHECKPOINT"));
    internal void EnableCompactObserverTrace()
    {
        if(!OwnerEur||FundingScenarioId is null||PolicyName!=EurGeneralProbe||researchFork)
            throw new InvalidOperationException("COMPACT_OBSERVER_TRACE_REPLAY_ONLY");
        facts.EnableCompaction();curve.EnableCompaction();
    }
    internal void EnableCompactCommonBookTrace()
    {
        if(!OwnerEur||FundingScenarioId is null||PolicyName is not (EurGeneralSelect or EurGeneralCash)||researchFork)
            throw new InvalidOperationException("COMPACT_COMMON_BOOK_TRACE_REPLAY_ONLY");
        facts.EnableCompaction();curve.EnableCompaction();
    }
    internal object HistoricalTraceFootprint()=>new {Facts=facts.Count,FactTail=facts.ResidentTailCount,
        FactChunks=facts.CompressedChunkCount,FactCompressedBytes=facts.CompressedBytes,
        Curve=curve.Count,CurveTail=curve.ResidentTailCount,CurveChunks=curve.CompressedChunkCount,
        CurveCompressedBytes=curve.CompressedBytes,Trips=trips.Count,History=eurHistory.Values.Sum(x=>x.Count),
        Opportunities=eurOpportunities.Count,Activity=eurDecisionActivity.Count,Plans=plans.Count};
    public LedgerEvent[] OriginalModelEvents=>facts.ToArray();
    public LedgerSummary ModelSummary=>model.Ledger.Summary();
    internal LedgerPosition? ModelHeldPosition(string id)=>model.Ledger.PositionSnapshot().SingleOrDefault(p=>p.Id==id);
    internal LedgerClosedFragment[] ModelClosedFragments()=>model.Ledger.ClosedFragments();
    internal LedgerClosedFundingSettlement[] ModelClosedFundingSettlements()=>model.Ledger.ClosedFundingSettlements();
    // Ephemeral research interval roster. Used by feasibility independent of
    // optional diagnostics; never persistent product state.
    HashSet<string>? remainingIntervalSymbols;
    internal HashSet<string> BeginRemainingIntervalObservation()
    {
        if(remainingIntervalSymbols is not null)throw new InvalidOperationException("REMAINING_INTERVAL_ALREADY_OBSERVED");
        var ledger=model.Ledger;
        return remainingIntervalSymbols=new HashSet<string>(ledger.PositionSnapshot().Select(x=>x.Symbol)
            .Concat(ledger.PendingSnapshot().Select(x=>x.Symbol)),StringComparer.Ordinal);
    }
    internal string[] EndRemainingIntervalObservation(HashSet<string> token)
    {
        if(!ReferenceEquals(token,remainingIntervalSymbols))throw new InvalidOperationException("REMAINING_INTERVAL_OBSERVER_IDENTITY");
        token.UnionWith(model.Ledger.PositionSnapshot().Select(x=>x.Symbol));
        token.UnionWith(model.Ledger.PendingSnapshot().Select(x=>x.Symbol));
        remainingIntervalSymbols=null;
        return token.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    }
    internal NativeFundedActionResearch.RemainingObservedSample CaptureRemainingObservedSample(decimal residual,
        int beforeFragments,int beforeFunding,NativeFundingCapital? funding,bool pathComplete)
    {
        var ledger=model.Ledger;
        return new(previousClock,residual,ledger.Summary(),ledger.PositionSnapshot(),ledger.PendingSnapshot(),
            ledger.ClosedFragments().Skip(beforeFragments).ToArray(),
            ledger.ClosedFundingSettlements().Skip(beforeFunding).ToArray(),funding,
            ledger.FundingChargeAuthorityKnown,pathComplete);
    }
    public string? FundingScenarioId=>fundingReserves?.ScenarioId;
    public Scp1ChoiceReceipt[] Scp1ChoiceReceipts=>scoredChoices.ToArray();
    public NativeIntegratedCalibrationState? IntegratedCalibration()=>integratedCalibration?.Checkpoint();
    public Ucp1Episode[] CompleteModelTrips=>trips.ToArray();
    public NativeEurOpportunity[] EurOpportunityReceipts=>eurOpportunities.ToArray();
    public NativeFundingExposure[] FundingExposureSnapshot()=>
        fundingReserves?.Checkpoint().Exposures??Array.Empty<NativeFundingExposure>();
    internal NativeFundingExposure[] FundingEvidenceWindows()=>
        fundingReserves?.EvidenceWindows()??Array.Empty<NativeFundingExposure>();
    public Ucp1ReconciledEpisode[] ReconciledModelEpisodes=>trips
        .Select(trip=>ReconcileCpe1Episode(trip,previousClock)).OfType<Ucp1ReconciledEpisode>()
        .OrderBy(trip=>trip.AvailableAt).ThenBy(trip=>trip.PositionId,StringComparer.Ordinal).ToArray();
    public bool Cpe1UnreconciledFunding=>cpe1UnreconciledFunding;
    public NativeFundedActionReceipt[] FundedActionReceipts=>fundedActions.ToArray();
    public Ucp1CurvePoint[] CommonBookEquityPath=>curve.ToArray();
    public IReadOnlyDictionary<string,int> ResearchDecisionCounts=>new Dictionary<string,int>(reasons,StringComparer.Ordinal);
    public string[] ActiveSymbols=>PlanValues.Where(p=>p.OpenAt>0 || p.Integrated is not null)
        .Select(p=>p.Symbol).Distinct(StringComparer.Ordinal).ToArray();
    public void UseFundedActionModel(NativeFundedActionModel snapshot, long nextClock)
    {
        snapshot.Validate();
        if (!StructuralPolicy || !NativeFundedActionValue.IsVariant(NativeStructuralOpportunity.Variant(policy)) ||
            snapshot.Adverse != AdverseCompletePolicy || nextClock <= previousClock ||
            snapshot.AvailableAt >= nextClock || snapshot.AvailableAt <= (fundedActionModel?.AvailableAt ?? 0L))
            throw new ArgumentException("FUNDED_ACTION_MODEL_UPDATE_NOT_CAUSAL");
        fundedActionModel = snapshot;
    }

    public string Checkpoint()=>Checkpoint(includeTrace: true);
    // Counterfactual forks need financial state and completed trips, not diagnostic traces.
    // Opt-out enables exact monetary/event-chain parity tests against full-trace forks.
    internal string ActionForkCheckpoint(bool suppressResearchTrace=true)
        =>Checkpoint(includeTrace: false, asResearchFork: suppressResearchTrace);
    string Checkpoint(bool includeTrace, bool asResearchFork=false)=>JsonSerializer.Serialize(CaptureCoreState(includeTrace,asResearchFork));
    internal Ucp1Checkpoint CaptureCoreState(bool includeTrace,bool asResearchFork=false,bool includeOriginalArchive=true)=>new Ucp1Checkpoint(
        Version,policy,model.Checkpoint(),broker.Checkpoint(),broker.AccountBinding,
        PlanValues.ToDictionary(p=>p.Id,StringComparer.Ordinal),new(lastSignalBar,StringComparer.Ordinal),
        previousClock,seq,proposed,admitted,openFills,expiredOpens,
        expiredCloses,closeRequests,rejections,sourceUnknownClocks,
        gapExposures,new(reasons,StringComparer.Ordinal),
        includeTrace ? facts.ToArray() : Array.Empty<LedgerEvent>(), trips.ToArray(),
        includeTrace ? curve.ToArray() : Array.Empty<Ucp1CurvePoint>(), lastBrokerEvidence,
        scoreModel,scoredChoices.ToArray(),integratedCalibration?.Checkpoint(),completeModels,completeProbe)
        { StructuralModels = structuralModels, FundedActionModel = fundedActionModel,
            FundedActions = fundedActions.Count == 0 ? null : fundedActions.ToArray(),
            ResearchFork = researchFork || asResearchFork,
            Cpe1UnreconciledFunding=cpe1UnreconciledFunding,
            AccruedFunding=fundingReserves?.Checkpoint(), EurCalibration=eurCalibration,
            EurDevelopmentProfile=eurDevelopmentProfile, ResearchInterruptions=researchInterruptions,
            OriginalDecisions=!asResearchFork&&!originalDecisionMemory.IsCompacted&&originalDecisionMemory.Snapshot() is {Length:>0} memory?memory:null,
            OriginalDecisionArchive=asResearchFork||!includeOriginalArchive?null:originalDecisionMemory.CompressedArchive() };
    static string Sha(string s)=>Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
    LedgerEvent Event(string kind,long at,string id="",string sym="",int side=0,
        decimal units=0,decimal price=0,decimal fee=0,decimal margin=0,
        decimal slip=0,string reason="UCP1_MODEL_UNTRANSMITTED",
        LedgerQuote[]? quotes=null,decimal financing=0m)
    {
        string eventId="UCP1/"+policy+"/"+(++seq)+"/"+kind+"/"+at;
        return new(eventId,at,kind,id,sym,side,units,price,fee,margin,
            slip,Math.Max(0,at-1),Math.Max(0,at-2),Latency,
            reason,Sha(eventId),quotes??Array.Empty<LedgerQuote>(),financing);
    }
    void Count(string s){reasons[s]=reasons.GetValueOrDefault(s)+1;}
    void Apply(LedgerEvent e)
    {
        if(Cpe1)model.ApplyOwnedResearchFact(e);
        else if(e.Kind=="MARK" && NativeIntegratedEconomicPolicy.IsPolicy(policy))
            model.RecordResearchMark(e);
        else model.ApplyResearchFacts(new[]{e});
        if(remainingIntervalSymbols is not null&&!string.IsNullOrWhiteSpace(e.PositionId)&&!string.IsNullOrWhiteSpace(e.Symbol))
            remainingIntervalSymbols.Add(e.Symbol);
        if(!researchFork) facts.Add(e);
    }
    static decimal Fee(LedgerQuote q,decimal units,int executionSide=1)
        =>NativeFundedLedger.Fee(q,units,executionSide);
    static string Week(long at)
    {
        var d=DateTimeOffset.FromUnixTimeMilliseconds(at).UtcDateTime;
        return ISOWeek.GetYear(d)+"-W"+ISOWeek.GetWeekOfYear(d).ToString("00",CultureInfo.InvariantCulture);
    }
    // Official account/event status is observed and reconciled in an
    // independent broker-only session. It never emits or authorizes MODEL_FILL.
    void ReadBroker(Ucp1BrokerFrame? b)
    {
        if(b is null)return;
        if(b.AccountType is not ("Netted" or "Hedged"))
        {
            lastBrokerEvidence="BROKER_ACCOUNT_TYPE_UNKNOWN_PROTECTIVE";return;
        }
        if(b.Identity.AccountBinding!=broker.AccountBinding)
        {
            // Replay fixtures may specify symbolic account identity; never
            // alias a broker account to a model EUR300 funding balance.
            lastBrokerEvidence="BROKER_ACCOUNT_BINDING_MISMATCH_PROTECTIVE";return;
        }
        var report=broker.Observe(b.Identity,b.AccountCashEur);
        lastBrokerEvidence="BROKER_"+b.AccountType+"_"+
            report.Status+"_NO_MODEL_IMPORT";
    }
    public static bool ModelSlotsPermitAdmission(LedgerSummary summary,
        LedgerEvent[] pendingFacts)
    {
        if(pendingFacts is null || summary.OpenPositions<0)
            throw new ArgumentException("UCP1_INVALID_MODEL_CAPACITY_INPUT");
        int open=pendingFacts.Count(x=>x.Kind=="REQUEST_OPEN");
        return summary.OpenPositions+open<2;
    }
    // FCP1 branch is separate from closed SCP1's existing allocator/receipts.
    // It uses the SAME native ledger, later-quote conditional fill and native
    // signal/structure/risk exit lifecycle, but never the positive-utility
    // requirement that invalidated the original FIRST control.
    Ucp1FrameResult AdvanceFcp1(long t,Ucp1Frame frame,
        List<(Ucp1DecisionSignal Signal,Ucp1MarketFrame Frame)> options)
    {
        var ledger=model.Ledger;
        var held=ledger.PositionSnapshot();
        var pending=ledger.PendingSnapshot();
        var activeIds=held.Select(x=>x.Id).Concat(pending.Where(x=>
            x.Kind=="REQUEST_OPEN").Select(x=>x.PositionId))
            .ToHashSet(StringComparer.Ordinal);
        decimal riskCommitted=plans.Where(x=>activeIds.Contains(x.Key))
            .Sum(x=>x.Value.RiskEur);
        var result=NativeFcp1FinancedSelection.Choose(policy,t,scoreModel!,
            options.Select(x=>new Fcp1Offer(x.Signal,x.Frame)).ToArray(),
            ledger.Summary(t),held,pending,riskCommitted,
            frame.IntermarketBreadth??0m,frame.Markets);
        foreach(var x in result.Examined)
        {
            bool selected=ReferenceEquals(x,result.Selected);
            scoredChoices.Add(new Scp1ChoiceReceipt(t,x.Signal.Symbol,
                x.Signal.Family,x.Signal.Side,x.CentralNetPerMinUnitEur,
                x.LowerNetPerMinUnitEur,x.FavorableProbability,
                "FCP1_EXPLORATORY_"+x.ScoreMethod,
                selected?"FCP1_SELECTED_AFTER_FINANCE":x.Reason));
            if(!x.Fundable){Count(x.Reason);rejections++;}
        }
        if(result.Selected is not null)
        {
            var x=result.Selected;var s=x.Signal;var m=x.Market;
            string id="UCP1/"+policy+"/"+s.Symbol+"/"+s.Family+"/"+t;
            // Model-only intent; neither Cloud nor Replay calls broker orders.
            Apply(Event("REQUEST_OPEN",t,id,s.Symbol,s.Side,x.Units,
                margin:m.Quote.MarginPerUnit,slip:m.SlippagePerSideQuote,
                reason:"NATIVE_CONDITIONAL_SELECTION"));
            plans[id]=new Ucp1Plan(id,s.Symbol,s.Family,s.Side,
                s.Atr,s.Equilibrium,x.ReservedAdverseRiskEur,0m,0m,0L,
                0m,0m,0m,0m,0L,false);
            admitted++;
        }
        else if(result.Examined.Length>0)
        {
            Count(result.Status);rejections++;
        }
        previousClock=t;
        var end=model.Ledger.Summary(t);
        if(!researchFork) curve.Add(new Ucp1CurvePoint(t,end.CashEur,end.LiquidationEquityEur,
            end.UsedMarginEur,end.OpenPositions,end.PendingIntents,
            end.CompleteRoundTrips));
        return new(policy,t,end,proposed,admitted,openFills,trips.Count,
            end.PendingIntents,end.OpenPositions,lastBrokerEvidence,
            end.EventChainHash);
    }

    public Ucp1FrameResult Advance(Ucp1Frame frame) =>
        Advance(frame, NativeStructuralOpportunity.Describe, NativeImpulseExhaustionResearch.Describe);

    internal Ucp1FrameResult Advance(Ucp1Frame frame,
        Func<Ucp1MarketFrame, NativeStructuralSetup?> describeLegacy,
        Func<Ucp1MarketFrame, NativeStructuralSetup?> describeExhaustion,
        NativeFundedActionProbe? actionProbe = null)
    {
        if(frame is null||frame.At<=previousClock||frame.At<=0||
           frame.At<=(eurCalibration?.ObservationThrough??-1L)||
           (frame.Protection is not null && !ModelsNativeStops)||
           (frame.Protection?.ExecutableIntentIds is not null &&
               (eurDevelopmentProfile?.ObserveIntentExecutionOnTicks!=true||!frame.Protection.BetweenDecisions))||
           (frame.ObservationEpisodeOnly && (policy!=EurGeneralProbe || FundingScenarioId is null))||
           frame.Markets is null||frame.Markets.Select(m=>m.Symbol)
               .Distinct(StringComparer.Ordinal).Count()!=frame.Markets.Length||
           frame.Markets.Any(m=>m.Symbol!=m.Quote.Symbol||
               m.Quote.At!=frame.At||m.M5 is null||m.M15 is null||
               m.Contract is null||m.Contract.Symbol!=m.Symbol||
               m.Contract.MinimumUnits<=0||m.SlippagePerSideQuote<0))
            throw new ArgumentException("UCP1_NONCAUSAL_OBSERVATION_OR_DUPLICATE_CLOCK");
        if(ExecutableBracketTerms)
            frame=frame with { Markets=frame.Markets.Select(m=>m.Integrated is { } e
                ? m with { Quote=m.Quote with {
                    LiquidationSlippagePerSide=NativeIntegratedEconomicPolicy.Slippage(m.Quote.Bid,m.Quote.Ask,
                        e.TickSize,AdverseCompletePolicy) } } : m).ToArray() };
        long t=frame.At;
        bool engineAvailable=researchInterruptions?.Available(t)??true;
        bool between=frame.Protection is { BetweenDecisions:true };
        var readyIntents=frame.Protection?.ExecutableIntentIds?.ToHashSet(StringComparer.Ordinal);
        var fundingEvidence=frame.FundingEvidence??Array.Empty<NativeAccruedFundingEvidence>();
        fundingReserves?.Validate(t,fundingEvidence);
        ReadBroker(frame.Broker);
        var by=frame.Markets.ToDictionary(m=>m.Symbol,StringComparer.Ordinal);
        var conditional=frame.ConditionalHoldingValuations??Array.Empty<LedgerQuote>();
        if(conditional.Length>0&&(FundingScenarioId is null||eurDevelopmentProfile?.UseMarketTimeFxValuation!=true||
            conditional.Any(q=>q.At!=t||by.ContainsKey(q.Symbol)||
                !model.Ledger.PositionSnapshot().Any(p=>p.Symbol==q.Symbol))||
            conditional.Select(q=>q.Symbol).Distinct(StringComparer.Ordinal).Count()!=conditional.Length))
            throw new ArgumentException("CONDITIONAL_HOLDING_VALUATION_BINDING");
        var quotes=frame.Markets.Select(x=>x.Quote).Concat(conditional)
            .OrderBy(x=>x.Symbol,StringComparer.Ordinal).ToArray();
        Apply(Event("MARK",t,reason:"AUTHENTIC_SOURCE_OR_PLATFORM_OBSERVATION",
            quotes:quotes));
        var start=model.Ledger.Summary(t);
        if(start.OpenPositions>0 && start.LiquidationEquityEur is null)
        {
            sourceUnknownClocks++;
            Count("UNKNOWN_HELD_LIQUIDATION_EQUITY_NO_NEW_ENTRY");
        }
        if(CaptureEurDiagnostics) RecordEurRiskObservation(t,"PRICE_MARK",frame);
        // CPE1: book already-held financing at this observed clock BEFORE
        // revalidating any pending OPEN. Unknown funding cannot fund new risk.
        if(fundingReserves is not null)
        {
            fundingReserves.Observe(t,fundingEvidence,(window,delta,proof)=>
                Apply(Event(window.ClosedAt is null?"FINANCING":"CLOSED_FUNDING_SETTLEMENT",
                    t,window.PositionId,window.Symbol,window.Side,
                    window.Units,reason:proof.ScenarioId is not null ?
                        "CONDITIONAL_SCENARIO_FUNDING_MODEL_SETTLEMENT" : window.ClosedAt is null?
                        "SUPPORTED_ACCRUED_FUNDING_MODEL_SETTLEMENT":"SUPPORTED_CLOSED_EXPOSURE_FUNDING_SETTLEMENT",
                    quotes:quotes,financing:delta) with {EvidenceHash=proof.SourceSha256,
                        AvailableAt=proof.AvailableAt,CalibratedThrough=proof.ThroughInclusive,LatencyMs=0,
                        FundingFromExclusive=window.ClosedAt is null?null:window.FromExclusive}));
            foreach(var id in fundingEvidence.Where(proof=>proof.LedgerAmount.HasValue)
                .Select(proof=>proof.PositionId).Distinct(StringComparer.Ordinal))
                if(trips.Find(trip=>trip.PositionId==id) is { } completed)
                    RememberCpe1Episode(completed,t);
            foreach(var held in model.Ledger.PositionSnapshot())
            {
                var unknown=fundingReserves.IsOutstanding(held.Id);
                plans[held.Id]=plans[held.Id] with {FinancingUnknown=unknown};
                cpe1UnreconciledFunding|=unknown;
            }
        }
        else if(Cpe1)
        {
            foreach(var held in model.Ledger.PositionSnapshot())
            {
                if(held.EntryAt>=t || !by.TryGetValue(held.Symbol,out var observed))
                    continue;
                var financed=Cpe1AccrueOrMarkFunding(plans[held.Id],held,observed,frame);
                plans[held.Id]=financed;
                if(financed.FinancingUnknown)cpe1UnreconciledFunding=true;
            }
        }
        if(ModelsNativeStops)
        {
            AdvanceNativeStops(frame, by);
            if(engineAvailable&&eurDevelopmentProfile?.UseWitnessedPortfolioDrawdownGuard==true)
                RequestWitnessedPortfolioProtection(frame);
            if(between&&readyIntents is not { Count:>0 })
                return RecordIntegratedFrame(t,model.Ledger.Summary(t),frame);
        }
        if(!engineAvailable)
        {
            // Only already modeled native broker stops and financing above
            // continue. Internal OPEN/CLOSE requests, adaptive decisions and
            // new portfolio-guard submissions cannot execute while absent.
            Count("RESEARCH_MXM_ENGINE_ABSENT_NATIVE_STOP_AND_FUNDING_ONLY");
            return RecordIntegratedFrame(t,model.Ledger.Summary(t),frame);
        }
        // Handle outstanding OPEN decisions first. A REQUEST is NOT a fill.
        foreach(var request in model.Ledger.PendingSnapshot()
            .Where(x=>x.Kind=="REQUEST_OPEN")
            .OrderBy(x=>x.PositionId,StringComparer.Ordinal).ToArray())
        {
            if(between && !readyIntents!.Contains(request.PositionId))continue;
            if(t-request.At>(Cpe1?2*300000L:ResponseWindow))
            {
                RememberOriginalUnfilled(plans[request.PositionId],frame,"INTENT_EXPIRED");
                Apply(Event("MODEL_OPEN_INTENT_EXPIRED",t,request.PositionId,
                    request.Symbol,request.Side,request.Units,
                    reason:"MODEL_UNTRANSMITTED_OPEN_RESPONSE_WINDOW_EXPIRED"));
                RemovePlan(request.PositionId);
                expiredOpens++;
                continue;
            }
            if(!by.TryGetValue(request.Symbol,out var input)||
               t<request.At+request.LatencyMs || t<=request.At)continue;
            var q=input.Quote;
            decimal px=request.Side>0?q.Ask+request.SlippagePerSide:
                q.Bid-request.SlippagePerSide;
            var plan=plans[request.PositionId];
            decimal fillUnits=request.Units;
            var plannedFill=px<=0m?null:Cpe1?Cpe1RecheckFill(plan,request,model.Ledger.Summary(t),input,px,frame,out fillUnits):
                CoherentIntegrated?CoherentFill(plan,input,model.Ledger.Summary(t),px):null;
            if(px<=0m || plan.Integrated is not null && (Cpe1 ? plannedFill is null :
                !CoherentIntegrated
                ?!IntegratedFillStillAdmissible(plan,input,start,px):plannedFill is null))
            {
                RememberOriginalUnfilled(plan,frame,"FILL_REVALIDATION_REJECTED");
                Apply(Event("MODEL_OPEN_INTENT_EXPIRED",t,request.PositionId,
                    request.Symbol,request.Side,request.Units,
                    reason:"MODEL_UNTRANSMITTED_OPEN_FUNDED_FILL_REJECTED"));
                RemovePlan(request.PositionId);
                expiredOpens++;
                Count("INTEGRATED_PLAN_INVALIDATED_BEFORE_FILL");
                continue;
            }
            try
            {
                bool resized=fillUnits!=request.Units;
                Apply(Event("OPEN_FILL",t,request.PositionId,request.Symbol,
                    request.Side,fillUnits,px,Fee(q,fillUnits,request.Side),
                    q.MarginPerUnit,request.SlippagePerSide,
                    "LATER_AUTHENTIC_QUOTE_CONDITIONAL_MODEL_FILL") with {ModelOpenRemainderCancelled=resized});
                var p=plans[request.PositionId];
                decimal risk=p.Integrated?.InitialRiskEur??(Math.Max(.00000001m,p.Atr*1.5m+
                    q.Ask-q.Bid+2m*request.SlippagePerSide)*fillUnits*q.EurDebit);
                var entry=px;
                plans[request.PositionId]=p with {OpenAt=t,Entry=entry,
                    Units=fillUnits,RiskEur=Cpe1&&plannedFill is not null?
                        plannedFill.InitialRiskEur:plannedFill?.Thesis?.StressedRiskAtFillEur??risk,Extreme=entry,
                    Stop=p.Integrated?.Stop??entry-request.Side*1.5m*p.Atr,LastObservedAt=t,
                    Integrated=plannedFill??p.Integrated,
                    EconomicEntry=Cpe1 ? new NativeJointOpportunityEntry(request.PositionId,
                        request.At,t,request.EvidenceHash,
                        p.Family,1,plannedFill!.InitialRewardEur,
                        plannedFill!.InitialRiskEur,
                        request.Side*fillUnits*px,fillUnits*q.MarginPerUnit,true)
                        { AdmissionProjectedRewardEur=p.Integrated!.InitialRewardEur,
                          AdmissionReservedRiskEur=p.Integrated!.InitialRiskEur,
                          FundedFillForecast=plannedFill!.FundedFillForecast } : p.EconomicEntry};
                RememberOriginalFill(plans[request.PositionId],input!,frame,plannedFill);
                fundingReserves?.Open(request.PositionId,request.Symbol,request.Side,fillUnits,t);
                if(resized)Count("EUR_FILL_VOLUME_REDUCED_TO_ADMISSION_BUDGET");
                openFills++;
                if(CaptureEurDiagnostics) RecordEurRiskObservation(t,between?"OPEN_FILL_TICK":"OPEN_FILL",frame,request.PositionId);
                if(between)Count("EUR_OPEN_FILL_CONDITIONAL_TICK");
            }
            catch(InvalidOperationException e) when(e.Message is
               ("NATIVE_LEDGER_UNFINANCED_MODEL_FILL" or
                "NATIVE_LEDGER_HELD_MARK_UNKNOWN"))
            {
                Apply(Event("MODEL_OPEN_INTENT_EXPIRED",t,request.PositionId,
                    request.Symbol,request.Side,request.Units,
                    reason:"MODEL_UNTRANSMITTED_OPEN_FUNDED_FILL_REJECTED"));
                RemovePlan(request.PositionId);expiredOpens++;
                Count("MODEL_UNFINANCED_ENTRY_AT_LATER_OBSERVED_QUOTE");
            }
        }

        bool deRisk=CoherentIntegrated && CoherentDeRisk(model.Ledger.Summary(t));
        // Every held position persists across observation gaps. SIR1 can only
        // expire UNTRANSMITTED close requests, never broker orders or positions.
        foreach(var held in model.Ledger.PositionSnapshot()
            .OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray())
        {
            if(held.EntryAt>=t||between&&!readyIntents!.Contains(held.Id))continue;
            if(!plans.TryGetValue(held.Id,out var p))
                throw new InvalidOperationException("UCP1_HELD_PLAN_MISSING");
            if(p.NativeStop is not null)continue; // The native trigger has priority over strategy exits.
            by.TryGetValue(held.Symbol,out var input);
            var q=input?.Quote;
            // CPE1's witnessed M5 stream has no legacy Integrated.Path.
            // Missing quotes or elapsed M5 clocks are actual gaps, not the
            // absence of a path that the frozen CPE1 input never requires.
            if(Cpe1 ? (q is null || !EurFrameFollows(input!,p.LastObservedAt,t)) :
               (t-p.LastObservedAt>(CoherentIntegrated?NativeIntegratedLifecycle.IntervalMs:60_000L) ||
                (p.Integrated is not null && input?.Integrated?.Path?.Complete!=true)))
            {
                p=p with {CrossedUnknownHistory=true};
                gapExposures++;
            }
            decimal direction=0;
            if(input is not null && p.Integrated?.Thesis is null)
            {
                var m15=input.M15.Where(x=>x.CloseAt<t).TakeLast(2).ToArray();
                if(m15.Length==2&&m15[0].CloseAt==m15[1].OpenAt)
                    direction=m15[1].Close-m15[0].Close;
            }
            NativeModelCloseInstruction? instruction=null;
            // A persistent protective request already owns settlement. Its
            // progress must not depend on fresh strategy comparisons/forecasts.
            bool protectivePending=model.Ledger.PendingSnapshot().Any(x=>x.PositionId==held.Id&&
                x.Kind=="REQUEST_CLOSE"&&NativeSimulatedCloseLifecycle.IsPersistentProtection(x.Reason));
            if(!between && protectivePending && Cpe1 && input is not null)
                p=Cpe1ObserveMark(p,held,input,frame);
            if(!between && !protectivePending && p.Integrated is not null && input is not null)
            {
                (p,instruction)=Cpe1?Cpe1Manage(p,held,input,frame):
                    ManageIntegrated(p,held,input,deRisk);
                if (instruction is null && StructuralPolicy &&
                    NativeFundedActionValue.IsVariant(NativeStructuralOpportunity.Variant(policy)))
                    (p,instruction)=ManageFundedAction(p,held,input,frame,actionProbe);
            }
            var state=new NativeModelCloseProtection(held.Id,
                p.Family=="EQUILIBRIUM_REPAIR"?"STRUCT":"ADAPT",
                new NativeExitSeed(p.Atr,p.Equilibrium),p.Stop,p.Extreme,
                p.LastObservedAt);
            bool integratedManages=Cpe1||p.Integrated?.Thesis is not null;
            var verdict=NativeSimulatedCloseLifecycle.Advance(model,state,
                new NativeModelCloseObservation(t,q,direction,integratedManages?0:t-1,
                    instruction,p.Integrated is not null,integratedManages),
                    Cpe1?2*300000L:NativeSimulatedCloseLifecycle.ModelCloseResponseWindowMs,
                    ownedModelLedger:Cpe1);
            if(!researchFork) facts.AddRange(verdict.AppliedFacts);
            if(fundingReserves is not null)
                foreach(var fact in verdict.AppliedFacts.Where(x=>x.Kind=="CLOSE_FILL"))
                    fundingReserves.Close(held.Id,fact.Units,t);
            expiredCloses+=verdict.AppliedFacts.Count(x=>
                x.Kind=="MODEL_CLOSE_INTENT_EXPIRED");
            closeRequests+=verdict.AppliedFacts.Count(x=>x.Kind=="REQUEST_CLOSE");
            if(Cpe1)
            {
                foreach(var fact in verdict.AppliedFacts.Where(x=>x.Kind is "REQUEST_CLOSE" or "CLOSE_FILL"))
                {
                    Count("CPE1_"+(fact.Units<held.Units?"REDUCE_":"CLOSE_")+fact.Kind);
                    if(between && fact.Kind=="CLOSE_FILL")Count("EUR_STRATEGY_CLOSE_FILL_CONDITIONAL_TICK");
                }
                if(q is not null && instruction is null &&
                   !verdict.AppliedFacts.Any(x=>x.Kind is "REQUEST_CLOSE" or "CLOSE_FILL"))
                    Count("CPE1_OBSERVED_HOLD_NO_NEW_CLOSE_EVENT");
            }
            if(q is not null)
            {
                decimal liquidation=NativeExecutableEconomics.ExitPrice(held.Side>0?q.Bid:q.Ask,
                    held.Side,q.LiquidationSlippagePerSide??held.SlippagePerSide);
                if(liquidation>0m)
                {
                    decimal movement=held.Side*(liquidation-
                        (held.EntryPrice??throw new InvalidOperationException("UCP1_NO_ENTRY")));
                    decimal eur=movement*held.Units*
                        (movement>=0?q.EurCredit:q.EurDebit);
                    p=p with {MfeEur=Math.Max(p.MfeEur,eur),
                        MaeEur=Math.Min(p.MaeEur,eur)};
                }
                else Count("HELD_EXECUTABLE_PRICE_UNKNOWN_NO_MFE_MAE_UPDATE");
            }
            p=p with {Extreme=verdict.Protection.FavorableExtreme,
                LastObservedAt=q is null?p.LastObservedAt:t};
            if(p.Integrated is { } active && !verdict.ModelPositionClosed &&
               verdict.AppliedFacts.Any(f=>f.Kind=="CLOSE_FILL"))
            {
                decimal reduced=verdict.AppliedFacts.Where(f=>f.Kind=="CLOSE_FILL").Sum(f=>f.Units);
                p=p with {RiskEur=p.RiskEur*(held.Units-reduced)/held.Units,
                    Integrated=active with {Reduced=true}};
            }
            plans[held.Id]=p;
            if(verdict.ModelPositionClosed)CompleteModelPosition(held,p,t);
        }
        // Signal time is LAST COMPLETED M5 clock, not the still-forming bar.
        // Selection is conducted in one C# portfolio allocator, not per asset.
        bool scp1=policy.StartsWith("SCP1_",StringComparison.Ordinal);
        bool fcp1=policy.StartsWith("FCP1_",StringComparison.Ordinal);
        if(NativeIntegratedEconomicPolicy.IsPolicy(policy))
            return AdvanceIntegrated(t, frame, describeLegacy, describeExhaustion, actionProbe);
        if(between || frame.ObservationEpisodeOnly&&frame.OpportunityToObserve is null)
            return RecordIntegratedFrame(t,model.Ledger.Summary(t),frame);
        if(policy!="CASH" && policy!="SCP1_CASH" && policy!="FCP1_CASH")
        {
            var options=new List<(Ucp1DecisionSignal Signal,Ucp1MarketFrame Frame)>();
            foreach(var m in frame.Markets.OrderBy(x=>x.Symbol,StringComparer.Ordinal))
            {
                if(scp1||fcp1)
                {
                    // The training cohort was sampled immediately AFTER a
                    // genuine completed M15 bar. Never apply that learned
                    // score to materially different mid-bar opportunity
                    // clocks or to an old bar after a source-window gap.
                    var completed15=m.M15.Where(x=>x.CloseAt<t).TakeLast(1).ToArray();
                    if(completed15.Length==0 ||
                       t-completed15[0].CloseAt>120000L)
                    {Count(fcp1?"FCP1_COMPLETED_M15_DECISION_CLOCK_STALE":
                        "SCP1_COMPLETED_M15_DECISION_CLOCK_STALE");continue;}
                }
                var signals=IsEurGeneral?DescribeEurGeneral(m,t,frame):Ucp1CausalSignals.Describe(m,t);
                if(signals.Length==0)continue;
                long completed=signals[0].LastCompletedM5At;
                if(lastSignalBar.GetValueOrDefault(m.Symbol)>=completed)continue;
                lastSignalBar[m.Symbol]=completed;
                var choices=policy switch {
                    "TRANSITION_ONLY"=>signals.Where(s=>s.Family=="RANGE_TRANSITION"),
                    "REPAIR_ONLY"=>signals.Where(s=>s.Family=="EQUILIBRIUM_REPAIR"),
                    "LONG" or "SCP1_LONG" or "FCP1_LONG"=>signals.Take(1).Select(s=>s with {Family="FUNDED_LONG_CONTROL",Side=1}),
                    "SHORT" or "SCP1_SHORT" or "FCP1_SHORT"=>signals.Take(1).Select(s=>s with {Family="FUNDED_SHORT_CONTROL",Side=-1}),
                    _=>signals.AsEnumerable()};
                // SCP1 never removes an alternative of the same instrument
                // before the learned economic selection. UCP1 exact closed
                // model retains its original Take(1) unchanged.
                foreach(var s in scp1||fcp1||Cpe1?choices:choices.Take(1))
                    if(!frame.ObservationEpisodeOnly || s==frame.OpportunityToObserve)options.Add((s,m));
            }
            proposed+=options.Count;
            if(fcp1)return AdvanceFcp1(t,frame,options);
            if(Cpe1)return AdvanceCpe1(t,frame,options);
            var ledger=model.Ledger;
            var summary=ledger.Summary(t);
            // Held position with REQUEST_CLOSE retains its booked exposure
            // but its pending close NEVER consumes an extra position slot.
            // Pending REQUEST_OPEN does reserve a future capacity slot.
            // All held/pending-open marks must be present before marginal
            // scenario construction; UNKNOWN is not a zero-price exposure.
            var pendingEntryFacts=ledger.PendingSnapshot()
                .Where(x=>x.Kind=="REQUEST_OPEN").ToArray();
            if(summary.LiquidationEquityEur is decimal equity &&
               summary.FreeMarginEur is decimal free && equity>210m &&
               (scp1 || ModelSlotsPermitAdmission(summary,pendingEntryFacts)) &&
               ledger.PositionSnapshot().All(x=>by.ContainsKey(x.Symbol)) &&
               pendingEntryFacts.All(x=>by.ContainsKey(x.Symbol)))
            {
                var baselines=new[]{"NORMAL","ADVERSE","PRESSURE"}
                    .Select(x=>new PortfolioScenario(x,t-1,true,0m,0m,0m,0m)).ToArray();
                var exposure=ledger.PositionSnapshot().Select(p=>
                    new ResearchExposureScenarios(p.Id,p.Symbol,p.Side,p.Units,
                        baselines.Select(s=>s with {
                            LossEur=2m*p.Units*by[p.Symbol].SlippagePerSideQuote*
                                by[p.Symbol].Quote.EurDebit,
                            MarginEur=p.Units*Math.Max(p.MarginPerUnit,
                                by[p.Symbol].Quote.MarginPerUnit)}).ToArray()))
                    .Concat(ledger.PendingSnapshot().Where(x=>x.Kind=="REQUEST_OPEN")
                    .Select(p=>new ResearchExposureScenarios(p.PositionId,p.Symbol,
                        p.Side,p.Units,baselines.Select(s=>s with {
                            LossEur=2m*p.Units*by[p.Symbol].SlippagePerSideQuote*
                                by[p.Symbol].Quote.EurDebit,
                            MarginEur=p.Units*Math.Max(p.MarginPerUnit,
                                by[p.Symbol].Quote.MarginPerUnit)}).ToArray())))
                    .ToArray();
                var offers=new List<EconomicOpportunity>();
                var terms=new List<ResearchEntryTerms>();
                var local=new Dictionary<string,Ucp1Plan>(StringComparer.Ordinal);
                // ALL SCP1 proposals are scored with the frozen, separately
                // trained native model BEFORE any family/symbol alternative
                // is discarded. Duplicate-symbol simultaneous exposure is
                // still forbidden in the common funded allocator.
                var sourceOffers=options.OrderBy(x=>x.Signal.Symbol,StringComparer.Ordinal)
                    .ThenBy(x=>x.Signal.Family,StringComparer.Ordinal).ToArray();
                var scpForecasts=new Dictionary<string,(Scp1Prediction Forecast,
                    decimal Central,decimal Lower,decimal LossPerUnit)>(
                        StringComparer.Ordinal);
                if(scp1)
                {
                    foreach(var (s,m) in sourceOffers)
                    {
                        string key=m.Symbol+"/"+s.Family+"/"+s.Side;
                        Scp1Prediction pred;
                        try
                        {
                            var feature=NativeScp1EconomicScorer.Features(
                                m.Symbol,t,s.Side,s.Family,m.M5,m.M15,
                                frame.IntermarketBreadth??0m);
                            pred=NativeScp1EconomicScorer.Predict(
                                scoreModel!,s.Family,s.Side,feature,
                                scoreModel!.Method);
                        }
                        catch(ArgumentException e)
                        {
                            Count("SCP1_FEATURE_UNAVAILABLE_"+e.Message);continue;
                        }
                        var q=m.Quote;
                        decimal riskPerUnit=1.5m*s.Atr;
                        decimal fee=Fee(q,m.Contract.MinimumUnits);
                        decimal costs=(q.Ask-q.Bid+2m*m.SlippagePerSideQuote)
                            *q.EurDebit+2m*fee/m.Contract.MinimumUnits;
                        decimal central=(decimal)pred.MeanR*riskPerUnit*
                            q.EurCredit-costs;
                        decimal lower=(decimal)pred.LowerConfidenceR*riskPerUnit*
                            q.EurDebit-costs;
                        decimal adverseLoss=riskPerUnit*q.EurDebit*
                            (decimal)Math.Max(1.5d,Math.Abs(pred.MeanNegativeR)+
                                pred.UncertaintyR);
                        scpForecasts[key]=(pred,central,lower,adverseLoss);
                        scoredChoices.Add(new Scp1ChoiceReceipt(t,m.Symbol,s.Family,
                            s.Side,central*m.Contract.MinimumUnits,
                            lower*m.Contract.MinimumUnits,pred.PWin,
                            scoreModel!.Method,"OBSERVED_NOT_YET_ADMITTED"));
                    }
                    // A ranker must select among ACTUALLY unoccupied
                    // independently financed alternatives. Never let a known
                    // held symbol at the head of the list mask a feasible
                    // candidate on another symbol before comparison.
                    var occupied=new HashSet<string>(
                        ledger.PositionSnapshot().Select(p=>p.Symbol).Concat(
                        ledger.PendingSnapshot().Select(p=>p.Symbol)),
                        StringComparer.Ordinal);
                    sourceOffers=sourceOffers.Where(x=>
                        !occupied.Contains(x.Frame.Symbol)).ToArray();
                    // Controls preserve causal first-candidate order. Ranking
                    // selects a single proposal only for SCORE; MARGINAL and
                    // ABSTAIN present ALL alternatives to the common allocator.
                    if(policy=="SCP1_SCORE" &&
                       scoreModel!.Method=="NO_SCORE")
                        sourceOffers=Array.Empty<(Ucp1DecisionSignal Signal,Ucp1MarketFrame Frame)>();
                    if(policy=="SCP1_SCORE" &&
                       scoreModel!.Method!="NO_SCORE")
                        sourceOffers=sourceOffers.Where(x=>
                            scpForecasts.ContainsKey(x.Frame.Symbol+"/"+
                                x.Signal.Family+"/"+x.Signal.Side))
                            .OrderByDescending(x=>scpForecasts[x.Frame.Symbol+"/"+
                                x.Signal.Family+"/"+x.Signal.Side].Lower)
                            .ThenBy(x=>x.Signal.Symbol,StringComparer.Ordinal)
                            .ThenBy(x=>x.Signal.Family,StringComparer.Ordinal)
                            .Take(1).ToArray();
                    if(policy is "SCP1_FIRST" or "SCP1_LONG" or "SCP1_SHORT")
                        sourceOffers=sourceOffers.Take(1).ToArray();
                    if(policy=="SCP1_ABSTAIN")
                        sourceOffers=scoreModel!.Method=="NO_SCORE"?
                            Array.Empty<(Ucp1DecisionSignal Signal,Ucp1MarketFrame Frame)>():
                            sourceOffers.Where(x=>scpForecasts.TryGetValue(
                                x.Frame.Symbol+"/"+x.Signal.Family+"/"+x.Signal.Side,
                                out var p)&&p.Lower>0m).ToArray();
                    if(policy=="SCP1_MARGINAL"&&scoreModel!.Method=="NO_SCORE")
                        sourceOffers=Array.Empty<(Ucp1DecisionSignal Signal,Ucp1MarketFrame Frame)>();
                }
                foreach(var (signal,m) in sourceOffers)
                {
                    if(ledger.PositionSnapshot().Any(x=>x.Symbol==signal.Symbol) ||
                       ledger.PendingSnapshot().Any(x=>x.Symbol==signal.Symbol))
                    {Count("ALREADY_HELD_OR_PENDING_SYMBOL");continue;}
                    decimal units=m.Contract.MinimumUnits,qCost=m.Quote.Ask-m.Quote.Bid;
                    decimal slip=m.SlippagePerSideQuote,qMargin=m.Quote.MarginPerUnit;
                    if(units<=0||slip<0||qMargin<=0||
                       m.Contract.VolumeStepUnits<=0 ||
                       m.Contract.MaximumUnits<units)
                    {Count("ORIGINAL_ACCOUNT_VOLUME_UNSUPPORTED");continue;}
                    decimal fee=Fee(m.Quote,units);
                    // UCP1 frozen exact path keeps its old amplitude estimate.
                    // SCP1 uses fitted conditional P(win), P(loss), signed
                    // reward size and explicit uncertainty, priced in EUR
                    // only from current genuine market/contract evidence.
                    decimal excess=signal.ExpectedMove-
                        (qCost+2m*slip+2m*fee/units/m.Quote.EurDebit);
                    decimal riskPerUnit=(1.5m*signal.Atr+qCost+2m*slip)*
                        m.Quote.EurDebit;
                    string scoreKey=m.Symbol+"/"+signal.Family+"/"+signal.Side;
                    bool found=scpForecasts.TryGetValue(scoreKey,out var prediction);
                    bool simpleControl=policy is "SCP1_FIRST" or "SCP1_LONG" or "SCP1_SHORT";
                    if(scp1 && !simpleControl && !found)
                    {Count("SCP1_SCORE_EVIDENCE_MISSING");continue;}
                    if(!scp1 && excess<=0)
                    {Count("NO_PREDECISION_COST_SURPLUS");continue;}
                    if(scp1 && !simpleControl && prediction.Central<=0)
                    {Count("SCP1_NONPOSITIVE_EXPECTED_FINANCIAL_SURPLUS");continue;}
                    if(scp1 && simpleControl)
                        Count("SCP1_NONLEARNED_SIMPLE_ADMISSION_BASELINE");
                    string id="UCP1/"+policy+"/"+signal.Symbol+"/"+
                        signal.Family+"/"+t;
                    var samples=baselines.Select((s,i)=>{
                        if(!scp1)return new OpportunityScenario(s.StateId,t-1,true,
                            excess*units*m.Quote.EurCredit*
                                (i==0?1m:i==1?.55m:-.3m),
                            0m,riskPerUnit*units*(i==2?1.5m:1m),
                            Math.Max(0,excess)*units*m.Quote.EurCredit);
                        // Fitted score is the central/adverse cash expectation;
                        // PRESSURE is a real uncertainty/loss scenario and no
                        // future quote or broker fill is manufactured.
                        decimal central=simpleControl?Math.Max(.000001m,
                            signal.Atr*m.Quote.EurCredit/2m-
                            (qCost+2m*slip)*m.Quote.EurDebit-
                            2m*fee/units):prediction.Central;
                        decimal lower=simpleControl?central/2m:prediction.Lower;
                        decimal pressure=simpleControl?riskPerUnit:
                            prediction.LossPerUnit;
                        decimal loss=pressure*(1m+
                            Math.Abs(frame.IntermarketBreadth??0m)*.5m);
                        return new OpportunityScenario(s.StateId,t-1,true,
                            i==0?central:i==1?lower:-pressure,
                            0m,loss*(i==2?1.5m:1m),
                            Math.Max(0m,central));
                    }).ToArray();
                    var grid=new AdaptiveRiskInputs(equity,0,free,
                        units,m.Contract.VolumeStepUnits,units,
                        qMargin,0,false,false,2,0m);
                    offers.Add(new EconomicOpportunity(id,signal.Family,m.Symbol,
                        m.Symbol,signal.Side,t,t-1,EvidenceLevel.Exploratory,
                        false,grid,samples));
                    terms.Add(new ResearchEntryTerms(id,Latency,slip,Sha(id)));
                    local[id]=new Ucp1Plan(id,m.Symbol,signal.Family,signal.Side,
                        signal.Atr,signal.Equilibrium,0m,0m,0m,0L,
                        0m,0m,0m,0m,0L,false);
                }
                if(offers.Count>0)
                {
                    try
                    {
                        string dId="UCP1/"+policy+"/"+t;
                        var d=new NativeResearchDecision(dId,t,
                            new ScenarioSizingInputs(equity,
                                Math.Max(equity,summary.ObservedPeakEur),free,
                                1m,1m,1m,1m,1m,2,0m),
                            baselines,offers.ToArray(),exposure,
                            terms.ToArray(),Sha(dId),
                            MaximumFundedOpenSlots:scp1?0:2);
                        var selected=model.DecideResearch(d);
                        foreach(var chosen in selected.Selection.Allocations)
                        {
                            var offer=offers.Single(x=>x.Id==chosen.Id);
                            var entry=terms.Single(x=>x.OpportunityId==chosen.Id);
                            // EXACT same fact constructed in DecideResearchCore,
                            // recorded for external event-chain verification.
                            var fact=new LedgerEvent("DECISION/"+d.Id+"/"+chosen.Id,t,
                                "REQUEST_OPEN",chosen.Id,offer.Symbol,offer.Direction,
                                chosen.Units,0m,0m,offer.VolumeGrid.MarginPerUnitEur,
                                entry.SlippagePerSide,offer.AvailableAt,
                                offer.CalibratedThrough,entry.LatencyMs,
                                "NATIVE_CONDITIONAL_SELECTION",entry.EvidenceHash,
                                Array.Empty<LedgerQuote>());
                            if(!researchFork) facts.Add(fact);
                            plans[chosen.Id]=local[chosen.Id];
                            admitted++;
                        }
                        foreach(var no in selected.Selection.Declined)
                        {Count(no.Reason);rejections++;}
                    }
                    catch(ArgumentException e){Count("UNIFIED_ADMISSION_"+e.Message);rejections++;}
                    catch(InvalidOperationException e){Count("UNIFIED_ADMISSION_"+e.Message);rejections++;}
                }
            }
            else if(options.Count>0){Count("COMMON_CAPITAL_OR_MARK_UNKNOWN");rejections+=options.Count;}
        }
        previousClock=t;
        var end=model.Ledger.Summary(t);
        if(!researchFork) curve.Add(new Ucp1CurvePoint(t,end.CashEur,end.LiquidationEquityEur,
            end.UsedMarginEur,end.OpenPositions,end.PendingIntents,
            end.CompleteRoundTrips));
        return new(policy,t,end,proposed,admitted,openFills,trips.Count,
            end.PendingIntents,end.OpenPositions,lastBrokerEvidence,
            end.EventChainHash);
    }
    public object OriginalOutcomeReport(long start,long calibrationStart,
        long evaluationStart,long end,string sourceSha256,bool includeTrace=true)
    {
        var last=model.Ledger.Summary();
        var complete=trips.ToArray();
        var stages=new[]{
            new {Name="DEVELOPMENT_GLOBALLY_EXPOSED",Lo=start,Hi=calibrationStart},
            new {Name="CALIBRATION_GLOBALLY_EXPOSED",Lo=calibrationStart,Hi=evaluationStart},
            new {Name="EVALUATION_GLOBALLY_EXPOSED",Lo=evaluationStart,Hi=end}
        };
        object Segment(string name,Ucp1Episode[] subset)
        {
            var wins=subset.Where(x=>x.NetEur>0).ToArray();
            var losses=subset.Where(x=>x.NetEur<0).ToArray();
            decimal sumGain=wins.Sum(x=>x.NetEur);
            decimal sumLoss=losses.Sum(x=>x.NetEur);
            return new {
                Name=name,CompleteConditionalFinancedModelTrips=subset.Length,
                ConditionalNetEurBeforeUnverifiedHistoricFinancing=subset.Sum(x=>x.NetEur),
                WinRate=subset.Length>0?(decimal?)wins.Length/subset.Length:null,
                ProfitFactor=losses.Length>0?(decimal?)(sumGain/-sumLoss):null,
                ExpectancyEurPerTrip=subset.Length>0?
                    (decimal?)subset.Average(x=>x.NetEur):null,
                PayoffWinLoss=losses.Length>0&&wins.Length>0?
                    (decimal?)(wins.Average(x=>x.NetEur)/
                        -losses.Average(x=>x.NetEur)):null,
                MeanR=subset.Where(x=>x.R is not null).Any()?
                    subset.Where(x=>x.R is not null).Average(x=>x.R!.Value):(decimal?)null,
                MedianNetEur=subset.Length>0?
                    (decimal?)subset.OrderBy(x=>x.NetEur)
                        .ElementAt(subset.Length/2).NetEur:null,
                WorstNetEur=subset.Length>0?(decimal?)subset.Min(x=>x.NetEur):null,
                BestNetEur=subset.Length>0?(decimal?)subset.Max(x=>x.NetEur):null,
                MeanSampledMfeEur=subset.Length>0?
                    (decimal?)subset.Average(x=>x.SampledMfeEur):null,
                MeanSampledMaeEur=subset.Length>0?
                    (decimal?)subset.Average(x=>x.SampledMaeEur):null,
                WithUnobservedExposureGap=subset.Count(x=>x.CrossedUnknownHistory),
                ModelFinancedCompleteTripsPerIsoWeek=subset
                    .GroupBy(x=>Week(x.CloseAt)).ToDictionary(x=>x.Key,x=>x.Count()),
                Reasons=subset.GroupBy(x=>x.ExitReason)
                    .ToDictionary(x=>x.Key,x=>x.Count()),
                ByFamily=subset.GroupBy(x=>x.Family)
                    .ToDictionary(x=>x.Key,x=>new {
                        Trades=x.Count(),ClosedNetEur=x.Sum(z=>z.NetEur)}),
                BySymbol=subset.GroupBy(x=>x.Symbol)
                    .ToDictionary(x=>x.Key,x=>new {
                        Trades=x.Count(),ClosedNetEur=x.Sum(z=>z.NetEur)})
            };
        }
        return new {
            Policy=policy,SourceSha256=sourceSha256,CapitalInitialEur=300m,
            Completed=Segment("ALL_GLOBALLY_EXPOSED",complete),
            Stages=stages.Select(s=>Segment(s.Name,complete.Where(x=>
                x.CloseAt>=s.Lo&&x.CloseAt<s.Hi).ToArray())).ToArray(),
            FinalCashEur=last.CashEur,
            LastSampledLiquidationEquityEur=last.LiquidationEquityEur,
            ClosedConditionalNetEurBeforeUnverifiedFunding=last.ClosedNetEur,
            SampledMaximumDrawdownNotContinuous=last.MaximumSampledDrawdown,
            MaximumObservedConcurrentOpen=curve.Count==0?0:curve.Max(x=>x.Held),
            MaximumObservedMarginEur=curve.Where(x=>x.UsedMarginEur is not null).Any()?
                (decimal?)curve.Where(x=>x.UsedMarginEur is not null)
                    .Max(x=>x.UsedMarginEur!.Value):null,
            PeakSampledEquityEur=curve.Where(x=>x.EquityEur is not null).Any()?
                (decimal?)curve.Where(x=>x.EquityEur is not null)
                    .Max(x=>x.EquityEur!.Value):null,
            HeldPositions=last.OpenPositions,PendingIntents=last.PendingIntents,
            proposed,admitted,openFills,expiredOpens,expiredCloses,
            closeRequests,rejections,sourceUnknownClocks,gapExposures,
            reasons,
            WeeklyCompleteFundedModelTrips=complete.GroupBy(x=>Week(x.CloseAt))
                .ToDictionary(x=>x.Key,x=>x.Count()),
            IndividualTrips=complete,
            SampledEquityCurve=includeTrace?curve.ToArray():Array.Empty<Ucp1CurvePoint>(),
            OriginalCSharpNativeLedgerEvents=includeTrace?facts.ToArray():Array.Empty<LedgerEvent>(),
            Scp1PredictionsAndPreselection=includeTrace?scoredChoices.ToArray():Array.Empty<Scp1ChoiceReceipt>(),
            ScoreModelMethod=Cpe1?"CPE1_CAUSAL_COMPLETED_GROSS_EUR_R_COST_AND_HOLD_VALUE":
                StructuralPolicy
                ? "CLOSED_MARKET_STRUCTURAL_AND_COMPLETE_POLICY_VALUE"
                : CompletePolicy?"COMPLETE_POLICY_SETTLED_EUR_EMPIRICAL_DISTRIBUTION":
                NativeIntegratedLifecycle.SelectsEconomically(policy)
                ?"FROZEN_CHRONOLOGICAL_TARGET_FIRST_FREQUENCY_WITH_STRESSED_EUR_PAYOFF":
                NativeIntegratedEconomicPolicy.IsPolicy(policy)
                    ?"FROZEN_CAUSAL_STRUCTURE_WITHOUT_FITTED_SCORE":scoreModel?.Method??"LEGACY_EXACT_UCP1",
            EventChainHash=last.EventChainHash,
            NoOrderSideEffect=true,NoCloudActivation=true,
            BrokerExecutedNetEur=(decimal?)null,
            CertifiedAdverseBrokerNetEur=(decimal?)null,
            CertifiedContinuousFloatingDd=(decimal?)null,
            CertifiedHard21=false,
            HistoricalFundingCertified=false,
            HistoricalTariffContinuityCertified=false,
            OriginalBrokerFillsCertified=false,
            Independent12MonthConfirmation=false,
            SourceQualification=NativeIntegratedEconomicPolicy.IsPolicy(policy)?
                "NATIVE_MULTICLASS_COMMON_BOOK_MODEL_WITH_ORIGINAL_PATH_AND_UNVERIFIED_HISTORICAL_FINANCING":
                scoreModel is null?
                "GLOBALLY_EXPOSED_ORIGINAL_SAMPLE_M5_M15_PROXY_CONDITIONAL":
                "GENUINE_ORIGINAL_COMPLETED_HXC1_M5_M15_AND_OEI1_ASOF_CONDITIONAL_NO_BROKER_FILLS"
        };
    }
}
