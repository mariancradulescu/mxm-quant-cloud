using System;

namespace Mxm.Core;

// Registered choices for conditional development using the existing EUR book.
// Immutable legacy runs retain their original default settings.
public sealed record NativeEurDevelopmentProfile(bool UseAvailableContext = false,
    decimal DistributionTargetRanges = 2m, int MinimumEpisodes = 20, int MinimumDays = 3,
    decimal DayPenalty = 1.645m, decimal StopReserveMultiplier = 1m)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? ModeledStopLatencyMs { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CaptureStudyDiagnostics { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CaptureOriginalDecisionMemory { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CompactOriginalDecisionMemory { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginalDecisionEpochId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeOriginalFeedbackOptions? OriginalDecisionFeedback { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool IncludeRecoveredStructure { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LearnFromOpportunityEpisodes { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ObserveIntentExecutionOnTicks { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseRecoveredLocalPayoff { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseExtendedLocalPayoff { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ObserveFamilyDirectionsOnClosedBars { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ModelFundingAtPriorClosedSessionQuote { get; init; }
    // A distinct research epoch; frozen historical accounting retains its
    // original model. New offers bind actual economic open and coverage.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseEconomicFundingIdentity {get;init;}

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseAdaptivePayoff { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseAdaptiveAllocation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseAdaptiveManagement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseRealizedForecastFeedback { get; init; }

    // New research-only context and calibration, opt-in to preserve historical studies.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CaptureVolatilityContext { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UsePredictiveCalibration { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseEconomicEstimatorObjective { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseSelectionAwarePredictiveGrid { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RevalidatePredictiveVolatilityAtFill { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeepAdmissionRiskAtFill { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ResizeWithinAdmissionRiskAtFill { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseJointMonetaryAllocation { get; init; }

    // Zero preserves the registered eight-wide search. New studies may select
    // any positive computational width without altering the OWNER risk gates.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int JointMonetarySearchWidth { get; init; }
    // Selection-only experiment: same funded geometry and observer outcomes.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseResourceFrontierAllocation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseRotatingOpportunityObservationClock { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseMechanismOpportunityObservationClock { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseFundedAdmissionCalibration { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseForecastBandCalibration { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CaptureClosedBarActivity { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? EconomicMechanism { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? EconomicManagement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseActivityMonetaryGate { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int FamilyBarrierHorizonBars { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int FamilyBarrierHistoryBars { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseNormalizedManagement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseMultiscaleBoundaryManagement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CaptureBoundaryInformation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PredictiveSignalSource { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseInnovationNetManagement {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RealizableSurfaceMode {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseHeldIncrementalValue {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UsePav1AsymmetricPathEntry { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CapturePairedTransitionEvidence { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool MinimumContractVolumeOnly { get; init; }

    // Optional research geometry. Null fields preserve every frozen original.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? EconomicGeometryTimeframe { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? EconomicStopRanges { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? EconomicOpportunityVolumeIndex { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AnchorEconomicGeometryToClosedStructure { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? EconomicManagementTimeframe { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool OptimizeEconomicOpportunityVolume { get; init; }

    // Separate identities preserve the original geometry/fill experiment.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool MatchEconomicTransitionHorizonAtFill { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int EconomicStructureLookbackBars { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ConfirmEconomicEntryOnM5 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool OptimizeTransitionNetVolume { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseMarketTimeFxValuation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequirePav1FastAgreement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequirePav1DualHorizonAtFill { get; init; }
    // Root is the original PAV1 recipe; additional components share its ledger.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeEurDevelopmentProfile[]? ComponentProfiles { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PrioritizePav1Component { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseRelationalCommonAdmission { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseRecentComplementaryTimeframes { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? RelationalAllocationMode { get; init; }

    internal NativeEurDevelopmentProfile? ComponentFor(string family)
    {
        if(ComponentProfiles is null||family==EconomicMechanism)return this;
        return ComponentProfiles.SingleOrDefault(x=>x.EconomicMechanism==family);
    }
    void VerifyComponents()
    {
        if(RelationalAllocationMode is not null && (!UseRelationalCommonAdmission || RelationalAllocationMode is not ("ORIGINAL_GREEDY" or "PROXY_GREEDY")))
            throw new ArgumentException("RELATIONAL_ALLOCATION_MODE");
        if(ComponentProfiles is null)
        {
            if(PrioritizePav1Component||UseRelationalCommonAdmission)throw new ArgumentException("COMPONENT_PRIORITY_REQUIRES_COMMON_BOOK");
            return;
        }
        if(ComponentProfiles.Length is <1 or >2||ComponentProfiles.Any(p=>p is null||
            p.ComponentProfiles is not null||p.PrioritizePav1Component||p.UseRelationalCommonAdmission||p.RelationalAllocationMode is not null)||
            ComponentProfiles.Select(p=>p.EconomicMechanism).Distinct().Count()!=ComponentProfiles.Length||
            EconomicMechanism!=NativeEconomicMechanisms.Transition||!RequirePav1DualHorizonAtFill||
            !UseRangeNormalizedPav1||!UseStandaloneEconomicProtection||!MinimumContractVolumeOnly||
            DistributionTargetRanges!=2.5m||EconomicGeometryTimeframe!="H1"||EconomicStopRanges!=.75m||
            EconomicManagement!="CAPTURE_VALUE"||PrioritizePav1Component&&ComponentProfiles.Length!=2||
            PrioritizePav1Component&&UseRelationalCommonAdmission)
            throw new ArgumentException("COMMON_COMPONENT_ROOT_BINDING");
        var root=this with {ComponentProfiles=null,PrioritizePav1Component=false,UseRelationalCommonAdmission=false,RelationalAllocationMode=null,RequirePav1DualHorizonAtFill=false,
            MatchEconomicTransitionHorizonAtFill=false,UseRangeNormalizedPav1=false};
        foreach(var p in ComponentProfiles)
        {
            var expected=p.EconomicMechanism switch
            {
                NativeEconomicMechanisms.Range=>root with {EconomicMechanism=NativeEconomicMechanisms.Range,
                    DistributionTargetRanges=2m,EconomicGeometryTimeframe="M15",EconomicStopRanges=1m,
                    PredictiveSignalSource="ORTHOGONAL_AMPLITUDE_PEERS"},
                NativeEconomicMechanisms.Activity=>root with {EconomicMechanism=NativeEconomicMechanisms.Activity,
                    PredictiveSignalSource="ORTHOGONAL_AMPLITUDE",FamilyBarrierHorizonBars=2},
                _=>throw new ArgumentException("COMMON_COMPONENT_FAMILY")
            };
            if(p!=expected)throw new ArgumentException("COMMON_COMPONENT_PROFILE_PARITY");
            p.Verify();
        }
    }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseRangeNormalizedPav1 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CalibrateTransitionFromFundedOutcomes { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int FundedTransitionPriorDays { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseArchivedTransitionOutcomes { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int Pav1TransitionBars { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequireMaturedCashForLargerVolume { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReserveObservedBarGaps { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllocatePav1AtMinimumVolume { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CompeteEconomicFamilies { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool IncludeRecoveredEconomicFamilies { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int RecoveredRidgeHorizons { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SelectEconomicManagementCausally { get; init; }

    // Selection-only hypothesis. It does not change shadow lifecycle geometry.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? LifecycleEstimator { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CaptureOpportunityPathEvidence { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UsePathDistributionManagement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseCompetitiveAsymmetricManagement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseWitnessedPortfolioDrawdownGuard { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PersistWitnessedPortfolioCloseUntilExecutable { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReservePreventiveDrawdownHeadroom { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequirePathTailCapacity { get; init; }
    // Optional research-only recency weighting without a permanent family prior.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int LifecycleRecencyHalfLifeDays { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CaptureLifecycleRecencyEvidence { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Pav1CompetitiveForecast { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int CompetitiveTransitionHistoryBars { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseCausalLifecycleRefresh { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CompetitiveOpportunitySource { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CaptureRegimeTransitionContext { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseRegimeTransitionPayoff { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SoftRegimeMode { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseMarginalCoMovementAllocation { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CompetitiveReverseNaturalTarget { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public decimal CompetitiveV33TargetRanges { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReserveMarginForStopRisk { get; init; }
    // Explicit historical standalone controls share the current protective gate.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseStandaloneEconomicProtection { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequireEconomicBoundaryEdge { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int BoundaryMinimumSamples { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int BoundaryMinimumDays { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseUnscaledBoundaryPaths { get; init; }
    // Opt-in completed multi-bar economic horizon; zero preserves the frozen one-bar policy.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int BoundaryHorizonBars { get; init; }

    internal string GeometryIdentity => FormattableString.Invariant(
        $"{UseAvailableContext}/{DistributionTargetRanges:G29}/{StopReserveMultiplier:G29}") +
        (ModeledStopLatencyMs is long latency ? FormattableString.Invariant($"/Trade/{latency}") : "") +
        (ObserveIntentExecutionOnTicks?"/TICK_INTENTS":"") +
        (IncludeRecoveredStructure?"/RANGE_TRANSITION+EQUILIBRIUM_REPAIR":"") +
        (ModelFundingAtPriorClosedSessionQuote?"/CLOSED_SESSION_FUNDING":"") +
        (UseEconomicFundingIdentity?"/ECONOMIC_FUNDING_IDENTITY_V1":"") +
        (ObserveFamilyDirectionsOnClosedBars?"/CLOSED_BAR_FAMILY_DIRECTION_OBSERVATION":"") +
        (UseRotatingOpportunityObservationClock?"/ROTATING_HOURLY_BUDGET_M5_PHASE_V1":"") +
        (UseMechanismOpportunityObservationClock?"/MECHANISM_NATIVE_PHASE_V1":"") +
        (CaptureVolatilityContext?"/CLOSED_BAR_RELATIVE_VOLATILITY_V2":"") +
        (CaptureRegimeTransitionContext?"/REGIME_TRANSITION_CONTEXT_V1":"") +
        (CaptureClosedBarActivity?"/CLOSED_BAR_ACTIVITY_V1":"") +
        (CaptureOpportunityPathEvidence?"/OBSERVED_LIFECYCLE_PATH_V1":"") +
        (UsePav1AsymmetricPathEntry?"/PAV1_ASYMMETRIC_PATH_ENTRY":"") +
        (PredictiveSignalSource is not null?"/SIGNAL_SOURCE:"+PredictiveSignalSource:"") +
        (UseInnovationNetManagement?"/INNOVATION_NET_REMAINING_V1":"") +
        (UseActivityMonetaryGate?"/V33_ACTIVITY_MONETARY_GATE":"") +
        (FamilyBarrierHorizonBars>0?$"/FAMILY_BARRIER_ENTRY_V1:{FamilyBarrierHorizonBars}":"") +
        (FamilyBarrierHistoryBars>0?$"/FAMILY_BARRIER_HISTORY_V1:{FamilyBarrierHistoryBars}":"") +
        (UseNormalizedManagement?"/NORMALIZED_STAGE_MANAGEMENT_V1":"") +
        (UseMultiscaleBoundaryManagement?"/MULTISCALE_BOUNDARY_MANAGEMENT_V1":"") +
        (CaptureBoundaryInformation is not null?"/CAPTURE_BOUNDARY_INFORMATION_V1:"+CaptureBoundaryInformation:"") +
        (EconomicMechanism is not null?$"/MECHANISM:{EconomicMechanism}/MANAGEMENT:{EconomicManagement}/MINIMUM:{MinimumContractVolumeOnly}":"") +
        (EconomicGeometryTimeframe is not null?FormattableString.Invariant($"/GEOMETRY:{EconomicGeometryTimeframe}/{EconomicStopRanges:G29}"):"") +
        (EconomicOpportunityVolumeIndex is int volume?FormattableString.Invariant($"/OBSERVED_VOLUME_INDEX:{volume}"):"") +
        (AnchorEconomicGeometryToClosedStructure?"/CLOSED_STRUCTURE_ANCHOR":"") +
        (OptimizeEconomicOpportunityVolume?"/OBSERVED_VOLUME_NET_REWARD_RISK":"") +
        (MatchEconomicTransitionHorizonAtFill?"/MATCH_TRANSITION_HORIZON_AT_FILL":"") +
        (EconomicStructureLookbackBars>0?$"/SWING_BARS:{EconomicStructureLookbackBars}/M5_TRUE_RANGE_BUFFER":"") +
        (ConfirmEconomicEntryOnM5?"/M5_ENTRY_CONFIRMATION":"") +
        (OptimizeTransitionNetVolume?"/JOINT_EXPECTED_TRANSITION_NET_VOLUME":"") +
        (UseMarketTimeFxValuation?"/CONDITIONAL_MARKET_TIME_FX":"") +
        (RequirePav1FastAgreement?"/PAV1_M15_AGREEMENT":"") +
        (RequirePav1DualHorizonAtFill?"/PAV1_EXPLICIT_H1_M15_FILL_ONLY_V1":"") +
        (ComponentProfiles is not null?"/COMMON_COMPONENTS_V1:"+string.Join("|",ComponentProfiles.OrderBy(p=>p.EconomicMechanism,StringComparer.Ordinal).Select(p=>p.GeometryIdentity))+"/PAV1_FIRST:"+PrioritizePav1Component:"") +
        (UseRelationalCommonAdmission?"/COMMON_RELATIONAL_H1_PROXY_V1":"") +
        (UseRecentComplementaryTimeframes?"/RECENT_CAUSAL_FINE_AMPLITUDE_V1":"") +
        (RelationalAllocationMode is not null?"/RELATIONAL_MODE:"+RelationalAllocationMode:"") +
        (UseRangeNormalizedPav1?"/PAV1_RANGE_NORMALIZED_CAUSAL":"") +
        (CalibrateTransitionFromFundedOutcomes?"/PAV1_FUNDED_MONETARY_CALIBRATION_V1":"") +
        (FundedTransitionPriorDays>0?$"/FUNDED_PRIOR_DAYS:{FundedTransitionPriorDays}":"") +
        (UseArchivedTransitionOutcomes?"/ARCHIVED_CONTROL_MATURED_OUTCOMES":"") +
        (Pav1TransitionBars>0?$"/PAV1_TRANSITION_BARS:{Pav1TransitionBars}":"") +
        (CompetitiveTransitionHistoryBars>0?$"/COMPETITIVE_TRANSITION_HISTORY:{CompetitiveTransitionHistoryBars}":"") +
        (CompetitiveOpportunitySource is not null?"/COMPETITIVE_OPPORTUNITY_SOURCE:"+CompetitiveOpportunitySource:"") +
        (CompetitiveReverseNaturalTarget?"/COMPETITIVE_REVERSE_NATURAL_TARGET_V1":"") +
        (CompetitiveV33TargetRanges>0m?FormattableString.Invariant($"/COMPETITIVE_V33_TARGET:{CompetitiveV33TargetRanges:G29}"):"") +
        (RequireMaturedCashForLargerVolume?"/MATURED_CASH_MARGINAL_VOLUME":"") +
        (ReserveObservedBarGaps?"/OBSERVED_GAP_RESERVE":"") +
        (ReserveMarginForStopRisk?"/STOP_ADJUSTED_MARGIN_HEADROOM":"") +
        (UseStandaloneEconomicProtection?"/STANDALONE_HISTORICAL_PROTECTION":"") +
        (RequireEconomicBoundaryEdge?"/VOLATILITY_NORMALIZED_BOUNDARY_ENTRY_EDGE":"") +
        (EconomicManagement is NativeEconomicMechanisms.BoundaryValue or NativeEconomicMechanisms.BoundaryReduce?
            $"/BOUNDARY_SUPPORT:{BoundaryMinimumSamples}/{BoundaryMinimumDays}/UNSCALED:{UseUnscaledBoundaryPaths}":"") +
        (BoundaryHorizonBars>0?$"/BOUNDARY_HORIZON_BARS:{BoundaryHorizonBars}":"") +
        (AllocatePav1AtMinimumVolume?"/PAV1_MINIMUM_VOLUME_MONETARY_ALLOCATION":"") +
        (CompeteEconomicFamilies?"/SEVEN_FAMILY_CAUSAL_COMMON_BOOK_V1":"") +
        (RealizableSurfaceMode is not null?"/REALIZABLE_SURFACE_V1:"+RealizableSurfaceMode:"") +
        (UseHeldIncrementalValue?"/HELD_INCREMENTAL_VALUE_V1":"") +
        (IncludeRecoveredEconomicFamilies?"/RECOVERED_HRC_SQP_TWC_RCP_VIA_V1":"") +
        (RecoveredRidgeHorizons>0?$"/NATIVE_RIDGE_30_60_MASK:{RecoveredRidgeHorizons}":"") +
        (SelectEconomicManagementCausally?"/MATURED_PAIRED_MANAGEMENT_CHOICE_V1":"") +
        (UseCompetitiveAsymmetricManagement?"/COMPETITIVE_ASYMMETRIC_MANAGEMENT_V1":"") +
        (UsePathDistributionManagement?"/CONDITIONAL_H1_PATH_MANAGEMENT_V1":"") +
        (UseWitnessedPortfolioDrawdownGuard?"/WITNESSED_PORTFOLIO_DRAWDOWN_GUARD_V1":"") +
        (PersistWitnessedPortfolioCloseUntilExecutable?"/PERSISTENT_MODEL_PORTFOLIO_PROTECTION":"") +
        (ReservePreventiveDrawdownHeadroom?"/PREVENTIVE_DD_RESERVED_HEADROOM":"") +
        (EconomicManagementTimeframe is not null?$"/MANAGEMENT_TIMEFRAME:{EconomicManagementTimeframe}":"") +
        (EconomicMechanism is not null&&KeepAdmissionRiskAtFill?$"/MECHANISM_KEEP_RISK/RESIZE:{ResizeWithinAdmissionRiskAtFill}":"");

    internal void Verify()
    {
        VerifyComponents();
        if(UseRecentComplementaryTimeframes&&(!UseStandaloneEconomicProtection||!UseWitnessedPortfolioDrawdownGuard||!ReserveMarginForStopRisk))
            throw new ArgumentException("RECENT_FINE_REQUIRES_EXISTING_PROTECTION");
        if(CaptureOriginalDecisionMemory&&string.IsNullOrWhiteSpace(OriginalDecisionEpochId))
            throw new ArgumentException("ORIGINAL_MEMORY_REQUIRES_REGISTERED_EXECUTION_IDENTITY");
        OriginalDecisionFeedback?.Verify();
        if(OriginalDecisionFeedback is not null&&(!CaptureOriginalDecisionMemory||UseFundedAdmissionCalibration||UseRealizedForecastFeedback))
            throw new ArgumentException("ORIGINAL_FEEDBACK_REQUIRES_ORIGINAL_MEMORY_AND_DISTINCT_ABLATION");
        if(UseMechanismOpportunityObservationClock&&(!UseResourceFrontierAllocation||!LearnFromOpportunityEpisodes||
            !ObserveFamilyDirectionsOnClosedBars||!CompeteEconomicFamilies||UseFundedAdmissionCalibration||
            UseRotatingOpportunityObservationClock||RecoveredRidgeHorizons!=0||!IncludeRecoveredEconomicFamilies||
            EconomicGeometryTimeframe!="M15"))
            throw new ArgumentException("MECHANISM_OBSERVER_PROFILE_BINDING");
        if(UseRotatingOpportunityObservationClock&&(!UseResourceFrontierAllocation||!LearnFromOpportunityEpisodes||
            !ObserveFamilyDirectionsOnClosedBars||!CompeteEconomicFamilies||UseFundedAdmissionCalibration))
            throw new ArgumentException("ROTATING_OBSERVER_PROFILE_BINDING");
        if(UseFundedAdmissionCalibration&&(!UseResourceFrontierAllocation||UseRealizedForecastFeedback))
            throw new ArgumentException("FUNDED_ADMISSION_CALIBRATION_REQUIRES_RESOURCE_DISTRIBUTION");
        if(UseResourceFrontierAllocation&&(!CompeteEconomicFamilies||LifecycleEstimator!="DISTRIBUTION_CONTEXT"||
            !CaptureOpportunityPathEvidence||!ReserveMarginForStopRisk||!UseWitnessedPortfolioDrawdownGuard))
            throw new ArgumentException("RESOURCE_FRONTIER_REQUIRES_FUNDED_PATH_DISTRIBUTION");
        if(RequirePav1DualHorizonAtFill&&(!UseStandaloneEconomicProtection||EconomicMechanism!=NativeEconomicMechanisms.Transition||
            !MatchEconomicTransitionHorizonAtFill||EconomicGeometryTimeframe!="H1"||RequirePav1FastAgreement||
            UsePav1AsymmetricPathEntry||CalibrateTransitionFromFundedOutcomes||!MinimumContractVolumeOnly))
            throw new ArgumentException("PAV1_DUAL_HORIZON_FILL_PROFILE");
        if(RealizableSurfaceMode is not null&&(RealizableSurfaceMode is not ("UNCONDITIONAL" or "CONTEXT" or "LEGACY_PATH" or "MULTI_RELATIVE" or "MULTI_RELATIVE_ADAPTIVE" or "MULTI_RELATIVE_MATCHED" or "MULTI_RELATIVE_MATCHED_EXECUTABLE")||
            !CompeteEconomicFamilies||!ReserveObservedBarGaps||!ReserveMarginForStopRisk||!ReservePreventiveDrawdownHeadroom||
            !UseWitnessedPortfolioDrawdownGuard||!PersistWitnessedPortfolioCloseUntilExecutable||!MinimumContractVolumeOnly||
            !UseMarketTimeFxValuation||LearnFromOpportunityEpisodes||LifecycleEstimator is not null||
            EconomicManagement is not ("BRACKET" or "CAPTURE_VALUE")))
            throw new ArgumentException("REALIZABLE_SURFACE_PROFILE");
        if(RealizableSurfaceMode is ("LEGACY_PATH" or "MULTI_RELATIVE" or "MULTI_RELATIVE_ADAPTIVE" or "MULTI_RELATIVE_MATCHED" or "MULTI_RELATIVE_MATCHED_EXECUTABLE")&&EconomicManagement!="BRACKET")
            throw new ArgumentException("RELATIVE_HORIZON_MATCHED_BRACKET_PROFILE");
        if(UseHeldIncrementalValue&&(RealizableSurfaceMode!="MULTI_RELATIVE_MATCHED_EXECUTABLE"||EconomicManagement!="BRACKET"||
            !KeepAdmissionRiskAtFill||!ResizeWithinAdmissionRiskAtFill||!ObserveIntentExecutionOnTicks))
            throw new ArgumentException("HELD_INCREMENTAL_VALUE_PROFILE");
        if(UseInnovationNetManagement&&(!NativeReconstructibleInnovation.IsSource(PredictiveSignalSource)||EconomicManagement=="BRACKET"))
            throw new ArgumentException("INNOVATION_NET_MANAGEMENT_PROFILE");
        if(PredictiveSignalSource is not null&&(!UseStandaloneEconomicProtection||
            !(((PredictiveSignalSource==NativeReconstructibleInnovation.Peer||NativeReconstructibleInnovation.IsRankSource(PredictiveSignalSource))&&EconomicMechanism==NativeEconomicMechanisms.Intermarket)||
              (PredictiveSignalSource==NativeReconstructibleInnovation.Shock&&EconomicMechanism==NativeEconomicMechanisms.Equilibrium)||
              (PredictiveSignalSource==NativeReconstructibleInnovation.Persistence&&EconomicMechanism==NativeEconomicMechanisms.Activity)||
              (PredictiveSignalSource=="REGIME_EXPANSION"&&EconomicMechanism is NativeEconomicMechanisms.Range or NativeEconomicMechanisms.Activity)||
              (PredictiveSignalSource=="CROSS_ASSET_LAG"&&EconomicMechanism==NativeEconomicMechanisms.Intermarket)||
              (PredictiveSignalSource is "ROBUST_EQUILIBRIUM_CENTER" or "ROBUST_EQUILIBRIUM_DISPERSION" or "ROBUST_EQUILIBRIUM_REPAIR_AMPLITUDE"&&EconomicMechanism==NativeEconomicMechanisms.Equilibrium)||
              (PredictiveSignalSource is "ROBUST_INTERMARKET_CENTER" or "ROBUST_INTERMARKET_DISPERSION" or "ROBUST_INTERMARKET_REPAIR_AMPLITUDE"&&EconomicMechanism==NativeEconomicMechanisms.Intermarket)||
              (PredictiveSignalSource is "ORTHOGONAL_BASE" or "ORTHOGONAL_PEERS" or "ORTHOGONAL_ALL"&&
                EconomicMechanism==NativeEconomicMechanisms.Intermarket)||
              ((NativeTrajectoryGeometry.IsMode(PredictiveSignalSource)||PredictiveSignalSource is "ORTHOGONAL_AMPLITUDE" or "ORTHOGONAL_FILTER" or "ORTHOGONAL_AMPLITUDE_LOCAL" or "ORTHOGONAL_AMPLITUDE_PEERS")&&
                EconomicMechanism is NativeEconomicMechanisms.Range or NativeEconomicMechanisms.Activity))))
            throw new ArgumentException("PREDICTIVE_SIGNAL_SOURCE_PROFILE");
        if(UseCompetitiveAsymmetricManagement&&(!CompeteEconomicFamilies||!UsePathDistributionManagement||EconomicMechanism!=NativeEconomicMechanisms.Scored))
            throw new ArgumentException("COMPETITIVE_ASYMMETRIC_MANAGEMENT_PROFILE");
        if((CapturePairedTransitionEvidence||UsePav1AsymmetricPathEntry||EconomicManagement==NativeEconomicMechanisms.AsymmetricPathHold)&&
            (!UseStandaloneEconomicProtection||!UseRangeNormalizedPav1||EconomicMechanism!=NativeEconomicMechanisms.Transition))
            throw new ArgumentException("PAV1_ASYMMETRIC_PROFILE");
        if(FamilyBarrierHistoryBars!=0&&(FamilyBarrierHistoryBars is not (144 or 288)||FamilyBarrierHorizonBars!=2||
            EconomicMechanism!=NativeEconomicMechanisms.Activity||EconomicGeometryTimeframe!="H1"||PredictiveSignalSource!="ORTHOGONAL_AMPLITUDE"))
            throw new ArgumentException("V33_EXTENDED_BARRIER_HISTORY_PROFILE");
        if(CaptureBoundaryInformation is not null&&(!UseStandaloneEconomicProtection||ComponentProfiles is not null||
            UseMultiscaleBoundaryManagement||UseNormalizedManagement||!RequirePav1DualHorizonAtFill||!UseRangeNormalizedPav1||
            EconomicMechanism!=NativeEconomicMechanisms.Transition||EconomicManagement!="CAPTURE_VALUE"||!MinimumContractVolumeOnly||
            CaptureBoundaryInformation is not ("H1" or "H1_M15")))
            throw new ArgumentException("CAPTURE_BOUNDARY_INFORMATION_PROFILE");
        if(UseMultiscaleBoundaryManagement&&(!UseStandaloneEconomicProtection||ComponentProfiles is not null||UseNormalizedManagement||
            EconomicManagement is not ("CAPTURE_VALUE" or "BRACKET")||EconomicMechanism is not
            (NativeEconomicMechanisms.Transition or NativeEconomicMechanisms.Equilibrium or NativeEconomicMechanisms.Intermarket)))
            throw new ArgumentException("MULTISCALE_BOUNDARY_MANAGEMENT_PROFILE");
        if(UseNormalizedManagement&&(!UseStandaloneEconomicProtection||EconomicMechanism!=NativeEconomicMechanisms.Transition||
            !RequirePav1DualHorizonAtFill||!UseRangeNormalizedPav1||EconomicManagement!="CAPTURE_VALUE"||
            EconomicManagementTimeframe is not ("H1" or "M15")||ComponentProfiles is not null))
            throw new ArgumentException("PAV1_STAGE_MANAGEMENT_PROFILE");
        if(FamilyBarrierHorizonBars!=0&&(FamilyBarrierHorizonBars is not (1 or 2)||!UseStandaloneEconomicProtection||
            !MinimumContractVolumeOnly||UseActivityMonetaryGate||EconomicGeometryTimeframe is not ("H1" or "M15")||
            EconomicMechanism is not (NativeEconomicMechanisms.Follow or NativeEconomicMechanisms.Reverse or NativeEconomicMechanisms.Range or NativeEconomicMechanisms.Activity)))
            throw new ArgumentException("FAMILY_BARRIER_ENTRY_PROFILE");
        if(UseActivityMonetaryGate&&(!UseStandaloneEconomicProtection||EconomicMechanism!=NativeEconomicMechanisms.Activity||EconomicGeometryTimeframe is null))
            throw new ArgumentException("ACTIVITY_MONETARY_GATE_PROFILE");
        if(EconomicManagement==NativeEconomicMechanisms.MarginalHoldClose&&!UseStandaloneEconomicProtection)
            throw new ArgumentException("MARGINAL_HOLD_CLOSE_STANDALONE_PROFILE");
        if(RecoveredRidgeHorizons is <0 or >3||RecoveredRidgeHorizons>0&&!IncludeRecoveredEconomicFamilies)
            throw new ArgumentException("RIDGE_REQUIRES_RECOVERED_COMMON_BOOK");
        if(IncludeRecoveredEconomicFamilies&&(!CompeteEconomicFamilies||EconomicStructureLookbackBars<1))
            throw new ArgumentException("RECOVERY_REQUIRES_COMMON_ECONOMIC_COMPETITION");
        if(RequirePathTailCapacity&&LifecycleEstimator is not ("DISTRIBUTION_LOCAL" or "DISTRIBUTION_CONTEXT" or "DISTRIBUTION_POOLED"))
            throw new ArgumentException("EUR_PATH_TAIL_REQUIRES_DISTRIBUTION");
        if(BoundaryMinimumSamples!=0&&BoundaryMinimumSamples<3||BoundaryMinimumDays<0)
            throw new ArgumentException("EUR_BOUNDARY_SUPPORT_PROFILE");
        if(BoundaryHorizonBars!=0&&(BoundaryHorizonBars is <2 or >6||
            EconomicManagement is not (NativeEconomicMechanisms.BoundaryValue or NativeEconomicMechanisms.BoundaryReduce)))
            throw new ArgumentException("EUR_BOUNDARY_HORIZON_PROFILE");
        if(RequireEconomicBoundaryEdge&&(!CompeteEconomicFamilies||
            EconomicManagement is not (NativeEconomicMechanisms.BoundaryValue or NativeEconomicMechanisms.BoundaryReduce)))
            throw new ArgumentException("EUR_BOUNDARY_EDGE_PROFILE");
        if(UseStandaloneEconomicProtection&&
            (CompeteEconomicFamilies||LearnFromOpportunityEpisodes||CaptureStudyDiagnostics||
             EconomicMechanism is not ("PAV1_LOCAL_TRANSITION" or "EQUILIBRIUM_REVERSION" or "INTERMARKET_DISLOCATION" or "M5_FOLLOW" or "M5_REVERSE" or "RANGE_CONTINUATION" or "V33_MULTISCALE_ACTIVITY")||
             !UseAvailableContext||!KeepAdmissionRiskAtFill||!ResizeWithinAdmissionRiskAtFill||
             !ReserveObservedBarGaps||!ReserveMarginForStopRisk||!UseWitnessedPortfolioDrawdownGuard||
             !ReservePreventiveDrawdownHeadroom||!PersistWitnessedPortfolioCloseUntilExecutable))
            throw new ArgumentException("EUR_STANDALONE_HISTORICAL_PROTECTION_PROFILE");
        if(ReserveMarginForStopRisk&&!CompeteEconomicFamilies&&!UseStandaloneEconomicProtection)throw new ArgumentException("EUR_STOP_ADJUSTED_MARGIN_PROFILE");
        if((PersistWitnessedPortfolioCloseUntilExecutable||ReservePreventiveDrawdownHeadroom)&&!UseWitnessedPortfolioDrawdownGuard)
            throw new ArgumentException("EUR_PORTFOLIO_PROTECTION_RECOVERY_PROFILE");
        if(UseWitnessedPortfolioDrawdownGuard&&(!CompeteEconomicFamilies&&!UseStandaloneEconomicProtection||!ObserveIntentExecutionOnTicks||
            !UseMarketTimeFxValuation||!ReserveMarginForStopRisk||ModeledStopLatencyMs is null))
            throw new ArgumentException("EUR_WITNESSED_PORTFOLIO_GUARD_PROFILE");
        if((CaptureRegimeTransitionContext||UseRegimeTransitionPayoff||UseMarginalCoMovementAllocation)&&
            (!CompeteEconomicFamilies||LifecycleEstimator!="CENTERED_TRANSFER"||!ReserveMarginForStopRisk||
             !ReservePreventiveDrawdownHeadroom||UseRegimeTransitionPayoff&&!CaptureRegimeTransitionContext))
            throw new ArgumentException("REGIME_MARGINAL_PROFILE");
        if(SoftRegimeMode is not null&&(SoftRegimeMode is not ("FAST" or "ALL")||!UseRegimeTransitionPayoff||!CaptureRegimeTransitionContext))
            throw new ArgumentException("SOFT_REGIME_PROFILE");
        if(CompetitiveOpportunitySource is not null&&(!CompeteEconomicFamilies||EconomicGeometryTimeframe!="H1"||
            CompetitiveOpportunitySource is not ("RANGE_RETEST" or "REPAIR_TURN" or "BOTH")))
            throw new ArgumentException("COMPETITIVE_OPPORTUNITY_SOURCE_PROFILE");
        if(UseCausalLifecycleRefresh&&(!CompeteEconomicFamilies||LifecycleRecencyHalfLifeDays!=0||
            LifecycleEstimator is not ("CENTERED_TRANSFER" or "CENTERED_COST_CONTEXT")))
            throw new ArgumentException("CAUSAL_LIFECYCLE_REFRESH_PROFILE");
        if(CaptureLifecycleRecencyEvidence&&LifecycleEstimator!="CENTERED_COST_CONTEXT"&&!UseCausalLifecycleRefresh)
            throw new ArgumentException("EUR_RECENCY_EVIDENCE_PROFILE");
        if(LifecycleRecencyHalfLifeDays!=0&&(LifecycleRecencyHalfLifeDays is <7 or >90||
            LifecycleEstimator!="CENTERED_COST_CONTEXT"||Pav1CompetitiveForecast is ("DIRECT" or "NORMALIZED_DIRECT" or "NORMALIZED_PERSISTENCE")))
            throw new ArgumentException("EUR_LIFECYCLE_RECENCY_PROFILE");
        if((CompetitiveReverseNaturalTarget||CompetitiveV33TargetRanges!=0m)&&(!CompeteEconomicFamilies||
            EconomicGeometryTimeframe!="H1"||DistributionTargetRanges!=2.5m||AnchorEconomicGeometryToClosedStructure||
            EconomicManagement!="TRANSITION_VALUE"||LifecycleEstimator!="CENTERED_TRANSFER"||
            CompetitiveV33TargetRanges is not (0m or 2m)))
            throw new ArgumentException("COMPETITIVE_FAMILY_GEOMETRY_PROFILE");
        if(CompetitiveTransitionHistoryBars!=0&&(CompetitiveTransitionHistoryBars is not (24 or 72)||
            !CompeteEconomicFamilies||EconomicGeometryTimeframe!="H1"||
            Pav1CompetitiveForecast is not ("NORMALIZED_DIRECT" or "NORMALIZED_PERSISTENCE")))
            throw new ArgumentException("COMPETITIVE_TRANSITION_HISTORY_PROFILE");
        if(Pav1CompetitiveForecast is not null&&(!CompeteEconomicFamilies||LifecycleEstimator is null||
            Pav1CompetitiveForecast is not ("DIRECT" or "CORROBORATED" or "NORMALIZED_DIRECT" or "NORMALIZED_PERSISTENCE")))
            throw new ArgumentException("EUR_PAV1_COMPETITIVE_FORECAST_PROFILE");
        if(LifecycleEstimator is not null&&(!CompeteEconomicFamilies||
            SelectEconomicManagementCausally||LifecycleEstimator is not ("CENTERED_LOCAL" or "CENTERED_TRANSFER" or "CENTERED_COST_CONTEXT" or "DISTRIBUTION_LOCAL" or "DISTRIBUTION_POOLED" or "DISTRIBUTION_CONTEXT" or "MATCHED_CONTEXT" or "MATCHED_CONTEXT_PEER" or "HIERARCHICAL_CONTEXT" or "HIERARCHICAL_COST_TRANSFER" or "PREQUENTIAL_MONETARY" or "PREQUENTIAL_REGRET" or "PREQUENTIAL_ACTION_REGRET")))
            throw new ArgumentException("EUR_LIFECYCLE_ESTIMATOR_PROFILE");
        if(SelectEconomicManagementCausally&&(!CompeteEconomicFamilies||!LearnFromOpportunityEpisodes||
            EconomicManagement!="TRANSITION_VALUE"))
            throw new ArgumentException("EUR_CAUSAL_MANAGEMENT_PROFILE");
        if(CompeteEconomicFamilies&&(EconomicMechanism!=NativeEconomicMechanisms.Scored||
            !UseAvailableContext||!KeepAdmissionRiskAtFill||!ResizeWithinAdmissionRiskAtFill||
            !ObserveIntentExecutionOnTicks||EconomicGeometryTimeframe is null||
            LearnFromOpportunityEpisodes&&!ObserveFamilyDirectionsOnClosedBars))
            throw new ArgumentException("EUR_COMPETITIVE_FAMILY_PROFILE");
        // Historical normalized RISK retains its original fill horizon for the
        // isolated allocation comparison. The fill still requires positive
        // gross and NET payoff, plus all existing admission/post-fill guards.
        if(CalibrateTransitionFromFundedOutcomes&&(!UseRangeNormalizedPav1||!UseStandaloneEconomicProtection||
            EconomicMechanism!=NativeEconomicMechanisms.Transition))
            throw new ArgumentException("PAV1_FUNDED_CALIBRATION_RESEARCH_PROFILE");
        if((FundedTransitionPriorDays!=0||UseArchivedTransitionOutcomes)&&(!CalibrateTransitionFromFundedOutcomes||FundedTransitionPriorDays!=12))
            throw new ArgumentException("FUNDED_TRANSITION_REGULARIZATION_PROFILE");
        bool isolatedNormalizedRiskAllocation=UseRangeNormalizedPav1&&UseStandaloneEconomicProtection;
        if(AllocatePav1AtMinimumVolume&&(EconomicMechanism!=NativeEconomicMechanisms.Transition||
            !MinimumContractVolumeOnly||(!MatchEconomicTransitionHorizonAtFill&&!isolatedNormalizedRiskAllocation)||
            !KeepAdmissionRiskAtFill||!ResizeWithinAdmissionRiskAtFill))
            throw new ArgumentException("PAV1_MINIMUM_MONETARY_ALLOCATION");
        if((UseRangeNormalizedPav1||RequirePav1FastAgreement||Pav1TransitionBars>0||RequireMaturedCashForLargerVolume||ReserveObservedBarGaps&&!CompeteEconomicFamilies&&!UseStandaloneEconomicProtection)&&
            EconomicMechanism!=NativeEconomicMechanisms.Transition||
            Pav1TransitionBars!=0&&Pav1TransitionBars is not (24 or 72)||
            RequireMaturedCashForLargerVolume&&!OptimizeTransitionNetVolume)
            throw new ArgumentException("PAV1_REGISTERED_MONETARY_PROFILE");
        if(MatchEconomicTransitionHorizonAtFill&&(EconomicMechanism is null||EconomicGeometryTimeframe is null)||
            EconomicStructureLookbackBars!=0&&(EconomicStructureLookbackBars<2||EconomicStructureLookbackBars>16||
                !AnchorEconomicGeometryToClosedStructure)||
            ConfirmEconomicEntryOnM5&&EconomicMechanism is null||
            OptimizeTransitionNetVolume&&(EconomicMechanism!=NativeEconomicMechanisms.Transition||
                MinimumContractVolumeOnly||OptimizeEconomicOpportunityVolume||EconomicOpportunityVolumeIndex is not null||
                !MatchEconomicTransitionHorizonAtFill||!KeepAdmissionRiskAtFill||!ResizeWithinAdmissionRiskAtFill))
            throw new ArgumentException("EUR_CAUSAL_LIFECYCLE_PROFILE");
        if(OptimizeEconomicOpportunityVolume&&(EconomicMechanism is null||MinimumContractVolumeOnly||EconomicOpportunityVolumeIndex is not null||!KeepAdmissionRiskAtFill||!ResizeWithinAdmissionRiskAtFill)||
            AnchorEconomicGeometryToClosedStructure&&(EconomicMechanism is null||EconomicGeometryTimeframe is null)||
            EconomicManagementTimeframe is not null&&(EconomicMechanism is null||EconomicManagement=="BRACKET"||
                !Enum.TryParse<NativeBarTimeframe>(EconomicManagementTimeframe,out var mtf)||!NativeClosedMarketContext.CoverageWindows.Any(x=>x.Timeframe==mtf))||
            EconomicGeometryTimeframe is not null&&
            (EconomicMechanism is null||!Enum.TryParse<NativeBarTimeframe>(EconomicGeometryTimeframe,out var tf)||
             !NativeClosedMarketContext.CoverageWindows.Any(x=>x.Timeframe==tf)||EconomicStopRanges is not >0m)||
            EconomicGeometryTimeframe is null&&EconomicStopRanges is not null||
            EconomicOpportunityVolumeIndex is <0||
            EconomicOpportunityVolumeIndex is not null&&(EconomicMechanism is null||MinimumContractVolumeOnly))
            throw new ArgumentException("EUR_MECHANISM_GEOMETRY_OR_VOLUME");
        if(EconomicMechanism is not null&&(!NativeEconomicMechanisms.All.Contains(EconomicMechanism,StringComparer.Ordinal)||
            !NativeEconomicMechanisms.Management.Contains(EconomicManagement,StringComparer.Ordinal)||UseAdaptivePayoff||
            LearnFromOpportunityEpisodes&&!CompeteEconomicFamilies||!UseAvailableContext)||EconomicManagement is not null&&EconomicMechanism is null)
            throw new ArgumentException("EUR_DISTINCT_MECHANISM_PROFILE");
        if (DistributionTargetRanges <= 0m || (!UseAvailableContext && DistributionTargetRanges != 2m) ||
            MinimumDays < 2 || MinimumEpisodes < MinimumDays ||
            DayPenalty < 0m || StopReserveMultiplier < 1m || ModeledStopLatencyMs is <= 0L ||
            (LearnFromOpportunityEpisodes || ObserveIntentExecutionOnTicks) && ModeledStopLatencyMs is null ||
            UseExtendedLocalPayoff&&!UseRecoveredLocalPayoff ||
            ObserveFamilyDirectionsOnClosedBars&&!LearnFromOpportunityEpisodes||
            UseAdaptivePayoff&&!UseRecoveredLocalPayoff||
            UsePredictiveCalibration&&(!UseAdaptivePayoff||!CaptureVolatilityContext||!UseExtendedLocalPayoff)||
            UseEconomicEstimatorObjective&&!UsePredictiveCalibration||
            UseSelectionAwarePredictiveGrid&&(!UsePredictiveCalibration||!UseEconomicEstimatorObjective)||
            RevalidatePredictiveVolatilityAtFill&&!UsePredictiveCalibration||
            KeepAdmissionRiskAtFill&&!UsePredictiveCalibration&&EconomicMechanism is null||
            ResizeWithinAdmissionRiskAtFill&&!KeepAdmissionRiskAtFill||
            UseJointMonetaryAllocation&&!UsePredictiveCalibration||
            JointMonetarySearchWidth<0||JointMonetarySearchWidth>0&&!UseJointMonetaryAllocation||
            UseForecastBandCalibration&&!UseSelectionAwarePredictiveGrid||
            (UseAdaptiveAllocation||UseAdaptiveManagement||UseRealizedForecastFeedback)&&!UseAdaptivePayoff)
            throw new ArgumentException("EUR_REGISTERED_DEVELOPMENT_PROFILE");
    }
}
