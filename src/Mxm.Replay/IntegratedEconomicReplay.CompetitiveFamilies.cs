using System.Text.Json;
using System.Diagnostics;
using System.Security.Cryptography;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record FactorialCheckpointBinding(string Protocol,string Source,string Protection,string Registry,
        string Scenario,string InputRevision,string? RunnerRevision,bool Bounded,bool Paired,bool CompactRegistry=false,bool CompactPath=false,bool StreamRegistry=false);
    sealed record FactorialCheckpointState(string Version,FactorialCheckpointBinding Binding,int Phase,long Through,long LastClock,
        Dictionary<string,HistoricalStreamState> Streams,Dictionary<string,string> Files,JsonElement[] Fits,
        JsonElement? Selection,EerEvidence.HoldingGapCheckpoint[] HoldingGaps,Dictionary<string,int> FxCounts,
        Dictionary<string,NativeMarketTimePrice> ClosedWitnesses,long Clocks,long MarketFrames,long BookAdvances,
        long ObserverAdvances,long CalibrationFits,long CalibrationLabels);
    static string FactorialFileSha(string path)
    {
        using var file=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
    }

    public static int RunCompetitiveFamilies(string protocolPath,string sourcePath,string directory,
        string protectionDirectory,string stressText,bool causalManagementStudy=false,bool estimatorStudy=false,bool earlierEstimatorStudy=false,
        bool boundaryStudy=false,bool multibarStudy=false,bool adaptiveStudy=false,bool controlledRecencyStudy=false,bool distributionStudy=false,string? valuationRegistryPath=null)
    {
        var elapsed=Stopwatch.StartNew();
        using var process=Process.GetCurrentProcess();
        long clocksProcessed=0, marketFrames=0, bookAdvances=0, observerAdvances=0;
        long calibrationFits=0, calibrationLabels=0;
        TimeSpan lastProgress=TimeSpan.MinValue;
        void Progress(string stage,long? historicalAt=null,int completedBooks=0,int? totalBooks=null,bool force=false)
        {
            var now=elapsed.Elapsed;
            if(!force&&lastProgress!=TimeSpan.MinValue&&now-lastProgress<TimeSpan.FromSeconds(15))return;
            lastProgress=now;
            process.Refresh();
            Console.WriteLine("MXM_ECONOMIC_PROGRESS "+JsonSerializer.Serialize(new
            {
                stage,scenario=stressText,historicalAt,completedBooks,totalBooks,
                remainingBooks=totalBooks.HasValue?(int?)(totalBooks.Value-completedBooks):null,
                clocksProcessed,marketFrames,bookAdvances,observerAdvances,calibrationFits,calibrationLabels,
                elapsedSeconds=now.TotalSeconds,workingSetBytes=process.WorkingSet64,
                peakWorkingSetBytes=process.PeakWorkingSet64,managedBytes=GC.GetTotalMemory(false),
                gen0=GC.CollectionCount(0),gen1=GC.CollectionCount(1),gen2=GC.CollectionCount(2)
            }));
            Console.Out.Flush();
        }
        Progress("READ_SOURCE",force:true);
        var pb=File.ReadAllBytes(protocolPath);
        var p=JsonSerializer.Deserialize<PavMarketPlan>(pb,Json)!;
        EerInput input;
        using(var sourceFile=File.OpenRead(sourcePath))
            input=JsonSerializer.Deserialize<EerInput>(sourceFile,Json)!;
        bool componentFeedbackStudy=earlierEstimatorStudy&&p.Study=="MONETARY_INDEPENDENT_NET_COMPONENT_1";
        bool originalFeedbackStudy=componentFeedbackStudy||earlierEstimatorStudy&&p.Study=="MONETARY_ORIGINAL_STAGE_FEEDBACK_1";
        bool fundedFeedbackStudy=distributionStudy&&p.Study=="MONETARY_FUNDED_ADMISSION_CALIBRATION_1";
        bool rotatingObserverStudy=distributionStudy&&p.Study=="MONETARY_ROTATING_OBSERVER_1";
        bool mechanismObserverStudy=distributionStudy&&p.Study=="MONETARY_MECHANISM_OBSERVER_1";
        bool resourceStudy=distributionStudy&&(p.Study=="MONETARY_RESOURCE_FRONTIER_1"||fundedFeedbackStudy||rotatingObserverStudy||mechanismObserverStudy);
        bool ridgeStudy=distributionStudy&&p.Study=="MONETARY_CAUSAL_RIDGE_COMMON_BOOK_1";
        bool transferStudy=distributionStudy&&p.Study=="MONETARY_HIERARCHICAL_COST_TRANSFER_1";
        bool commonAsymmetryStudy=distributionStudy&&p.Study=="MONETARY_COMMON_ASYMMETRIC_MANAGEMENT_1";
        bool hierarchyStudy=distributionStudy&&p.Study=="MONETARY_HIERARCHICAL_OPPORTUNITY_1";
        bool matchedStudy=distributionStudy&&p.Study=="MONETARY_MATCHED_OPPORTUNITY_1";
        bool estateStudy=distributionStudy&&(p.Study=="MONETARY_FULL_ESTATE_COMPETITION_1"||ridgeStudy||matchedStudy||hierarchyStudy||transferStudy||commonAsymmetryStudy||resourceStudy);
        bool persistentStudy=distributionStudy&&(p.Study=="MONETARY_PERSISTENT_RISK_RECOVERY_1"||estateStudy);
        bool riskStudy=distributionStudy&&(p.Study=="MONETARY_WITNESSED_RISK_GEOMETRY_1"||persistentStudy);
        bool factorialStudy=distributionStudy&&(p.Study=="MONETARY_MANAGEMENT_FACTORIAL_1"||riskStudy);
        bool regimeStudy=earlierEstimatorStudy&&p.Study=="MONETARY_EARLIER_REGIME_COMPLEMENTARITY_1";
        bool softRegimeStudy=earlierEstimatorStudy&&p.Study=="MONETARY_EARLIER_SOFT_REGIME_1";
        bool opportunitySourceStudy=earlierEstimatorStudy&&p.Study=="MONETARY_EARLIER_OPPORTUNITY_SOURCE_1";
        bool causalRefreshStudy=earlierEstimatorStudy&&p.Study=="MONETARY_EARLIER_CAUSAL_REFRESH_1";
        bool transitionSupportStudy=softRegimeStudy||regimeStudy||opportunitySourceStudy||causalRefreshStudy||earlierEstimatorStudy&&p.Study=="MONETARY_EARLIER_TRANSITION_SUPPORT_1";
        bool persistenceGridStudy=transitionSupportStudy||earlierEstimatorStudy&&p.Study=="MONETARY_EARLIER_PREDICTIVE_PERSISTENCE_1";
        bool familyGeometryStudy=regimeStudy||earlierEstimatorStudy&&p.Study=="MONETARY_EARLIER_FAMILY_GEOMETRY_1";
        bool geometryGridStudy=originalFeedbackStudy||familyGeometryStudy||persistenceGridStudy||earlierEstimatorStudy&&p.Study=="MONETARY_EARLIER_FUNDED_GEOMETRY_GRID_1";
        bool costStudy=estimatorStudy&&!earlierEstimatorStudy&&p.Study=="MONETARY_COST_CONTEXT_GEOMETRY_1";
        decimal stress=decimal.Parse(stressText,System.Globalization.CultureInfo.InvariantCulture);
        string planHash=GeneralSha(pb),sourceHash=FactorialFileSha(sourcePath);
        if(componentFeedbackStudy)VerifyComponentStagePlan(p,input,stress);
        else if(originalFeedbackStudy)VerifyOriginalStagePlan(p,input,stress);
        else
        {
        if(p.Study!=(softRegimeStudy?"MONETARY_EARLIER_SOFT_REGIME_1":regimeStudy?"MONETARY_EARLIER_REGIME_COMPLEMENTARITY_1":mechanismObserverStudy?"MONETARY_MECHANISM_OBSERVER_1":rotatingObserverStudy?"MONETARY_ROTATING_OBSERVER_1":fundedFeedbackStudy?"MONETARY_FUNDED_ADMISSION_CALIBRATION_1":resourceStudy?"MONETARY_RESOURCE_FRONTIER_1":commonAsymmetryStudy?"MONETARY_COMMON_ASYMMETRIC_MANAGEMENT_1":transferStudy?"MONETARY_HIERARCHICAL_COST_TRANSFER_1":hierarchyStudy?"MONETARY_HIERARCHICAL_OPPORTUNITY_1":matchedStudy?"MONETARY_MATCHED_OPPORTUNITY_1":ridgeStudy?"MONETARY_CAUSAL_RIDGE_COMMON_BOOK_1":estateStudy?"MONETARY_FULL_ESTATE_COMPETITION_1":persistentStudy?"MONETARY_PERSISTENT_RISK_RECOVERY_1":riskStudy?"MONETARY_WITNESSED_RISK_GEOMETRY_1":factorialStudy?"MONETARY_MANAGEMENT_FACTORIAL_1":distributionStudy?"MONETARY_PATH_DISTRIBUTION_1":controlledRecencyStudy?"MONETARY_CONTROLLED_RECENCY_1":adaptiveStudy?"MONETARY_CAUSAL_RECENCY_COMPETITION_1":multibarStudy?"MONETARY_NET_HORIZON_CROSS_CONTEXT_1":boundaryStudy?"MONETARY_BOUNDARY_LIFECYCLE_1":costStudy?"MONETARY_COST_CONTEXT_GEOMETRY_1":opportunitySourceStudy?"MONETARY_EARLIER_OPPORTUNITY_SOURCE_1":causalRefreshStudy?"MONETARY_EARLIER_CAUSAL_REFRESH_1":transitionSupportStudy?"MONETARY_EARLIER_TRANSITION_SUPPORT_1":persistenceGridStudy?"MONETARY_EARLIER_PREDICTIVE_PERSISTENCE_1":familyGeometryStudy?"MONETARY_EARLIER_FAMILY_GEOMETRY_1":geometryGridStudy?"MONETARY_EARLIER_FUNDED_GEOMETRY_GRID_1":earlierEstimatorStudy?"MONETARY_EARLIER_LIFECYCLE_ESTIMATION_1":estimatorStudy?"MONETARY_LIFECYCLE_ESTIMATION_1":causalManagementStudy?"MONETARY_CAUSAL_MANAGEMENT_1":"MONETARY_COMPETITIVE_FAMILIES_1")||p.Exposure!=ExposedDevelopment||
            p.Start!=input.Start||p.End!=input.End||p.SourceProtocolSha256!=input.ProtocolSha256||
            p.EvidenceManifestSha256!=input.EvidenceManifestSha256||(estateStudy?(input.Markets.Length==0||!p.OriginalInstruments.Order().SequenceEqual(input.Markets.Select(m=>m.Market.Name).Order())):((multibarStudy||adaptiveStudy||distributionStudy)?input.Markets.Length is not (7 or 29):input.Markets.Length!=(earlierEstimatorStudy?7:29)))||
            input.Markets.Select(m=>m.Market.Name).Distinct().Count()!=input.Markets.Length||
            !(p.Start<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End)||
            !p.Stresses.SequenceEqual(new[]{0m,.5m,1m})||!p.Stresses.Contains(stress)||
            p.Variants.Length!=(softRegimeStudy?2:regimeStudy?7:resourceStudy||commonAsymmetryStudy||hierarchyStudy||transferStudy?1:matchedStudy?2:estateStudy?4:factorialStudy?8:distributionStudy?4:controlledRecencyStudy?3:adaptiveStudy?4:multibarStudy?6:boundaryStudy?13:costStudy?7:opportunitySourceStudy||causalRefreshStudy?3:transitionSupportStudy?4:familyGeometryStudy?3:geometryGridStudy?6:earlierEstimatorStudy?9:estimatorStudy?5:causalManagementStudy?3:2)||p.Variants.Select(v=>v.Id).Distinct().Count()!=p.Variants.Length||
            p.Variants.Any(v=>v.UniverseCount!=input.Markets.Length||!v.Profile.CompeteEconomicFamilies||
                !v.Profile.LearnFromOpportunityEpisodes||!v.Profile.ObserveFamilyDirectionsOnClosedBars||
                !v.Profile.UseMarketTimeFxValuation||!v.Profile.ReserveObservedBarGaps)||
            !p.Variants.Select(v=>v.Profile.EconomicManagement).ToHashSet().SetEquals(
                distributionStudy?new[]{NativeEconomicMechanisms.MonetaryReduce}:controlledRecencyStudy?new[]{"CAPTURE_VALUE"}:
                adaptiveStudy?new[]{"TRANSITION_VALUE","CAPTURE_VALUE",NativeEconomicMechanisms.MonetaryReduce}:
                multibarStudy?new[]{"TRANSITION_VALUE",NativeEconomicMechanisms.MonetaryReduce,"CAPTURE_VALUE",NativeEconomicMechanisms.BoundaryValue,NativeEconomicMechanisms.BoundaryReduce}:
                boundaryStudy?new[]{"TRANSITION_VALUE",NativeEconomicMechanisms.MonetaryReduce,NativeEconomicMechanisms.BoundaryValue,NativeEconomicMechanisms.BoundaryReduce}:
                costStudy?new[]{"TRANSITION_VALUE",NativeEconomicMechanisms.MonetaryReduce,"CAPTURE_VALUE"}:
                persistenceGridStudy||familyGeometryStudy?new[]{"TRANSITION_VALUE"}:
                new[]{"TRANSITION_VALUE",NativeEconomicMechanisms.MonetaryReduce}))
            throw new InvalidDataException("COMPETITIVE_FAMILY_STUDY_BINDING");
        if(causalManagementStudy&&p.Variants.Count(v=>v.Profile.SelectEconomicManagementCausally)!=1||
            !causalManagementStudy&&p.Variants.Any(v=>v.Profile.SelectEconomicManagementCausally))
            throw new InvalidDataException("CAUSAL_MANAGEMENT_VARIANT_BINDING");
        if(earlierEstimatorStudy&&(!estimatorStudy||input.Markets.Length!=7||
            !p.OriginalInstruments.Order().SequenceEqual(input.Markets.Select(m=>m.Market.Name).Order())))
            throw new InvalidDataException("EARLIER_ESTIMATOR_UNIVERSE_BINDING");
        if(earlierEstimatorStudy&&!geometryGridStudy&&p.Variants.Count(v=>v.Profile.Pav1CompetitiveForecast is not null)!=3||
            !earlierEstimatorStudy&&!costStudy&&!boundaryStudy&&!factorialStudy&&p.Variants.Any(v=>v.Profile.Pav1CompetitiveForecast is not null))
            throw new InvalidDataException("EARLIER_PAV1_FORECAST_ABLATION_BINDING");
        if((boundaryStudy||multibarStudy)&&(p.Variants.Count(v=>v.Profile.Pav1CompetitiveForecast=="DIRECT")!=2||
            p.Variants.Any(v=>v.Profile.Pav1CompetitiveForecast is not (null or "DIRECT"))))
            throw new InvalidDataException("BOUNDARY_RECOVERED_DIRECT_CONTROLS_BINDING");
        if(multibarStudy&&(!estimatorStudy||!boundaryStudy||
            p.Variants.Any(v=>!v.Profile.ReserveMarginForStopRisk)||
            p.Variants.Count(v=>v.Profile.BoundaryHorizonBars>0)!=3||
            p.Variants.Any(v=>v.Profile.BoundaryHorizonBars>0&&
                (v.Profile.EconomicManagementTimeframe is not ("M5" or "M15")||
                 v.Profile.BoundaryHorizonBars*(v.Profile.EconomicManagementTimeframe=="M5"?5:15)>30))||
            (input.Markets.Length==7&&!p.OriginalInstruments.Order().SequenceEqual(input.Markets.Select(m=>m.Market.Name).Order()))))
            throw new InvalidDataException("MULTIBAR_CROSS_CONTEXT_BINDING");
        if(adaptiveStudy&&!distributionStudy&&(!estimatorStudy||p.Variants.Any(v=>!v.Profile.ReserveMarginForStopRisk||
                (!controlledRecencyStudy&&v.Profile.LifecycleRecencyHalfLifeDays<=0)||v.Profile.LifecycleEstimator!="CENTERED_COST_CONTEXT"||
                v.Profile.Pav1CompetitiveForecast is not null)||
            (input.Markets.Length==7&&!p.OriginalInstruments.Order().SequenceEqual(input.Markets.Select(m=>m.Market.Name).Order()))))
            throw new InvalidDataException("ADAPTIVE_RECENCY_COMPETITION_BINDING");
        if(controlledRecencyStudy&&(!adaptiveStudy||
            !p.Variants.Select(v=>v.Profile.LifecycleRecencyHalfLifeDays).Order().SequenceEqual(new[]{0,14,28})||
            p.Variants.Any(v=>!v.Profile.CaptureLifecycleRecencyEvidence)||
            p.Variants.Select(v=>v.Profile with {LifecycleRecencyHalfLifeDays=0}).Distinct().Count()!=1))
            throw new InvalidDataException("CONTROLLED_RECENCY_PROFILE_PARITY");
        if(costStudy&&(p.Variants.Any(v=>!v.Profile.ReserveMarginForStopRisk)||
            p.Variants.Count(v=>v.Profile.LifecycleEstimator=="CENTERED_COST_CONTEXT")!=6)||
            !geometryGridStudy&&!costStudy&&!boundaryStudy&&!adaptiveStudy&&!distributionStudy&&p.Variants.Any(v=>v.Profile.ReserveMarginForStopRisk||v.Profile.LifecycleEstimator=="CENTERED_COST_CONTEXT"))
            throw new InvalidDataException("COST_CONTEXT_GEOMETRY_BINDING");
        if(estimatorStudy&&p.Variants.Any(v=>v.Profile.LifecycleEstimator is null)||
            !estimatorStudy&&p.Variants.Any(v=>v.Profile.LifecycleEstimator is not null))
            throw new InvalidDataException("LIFECYCLE_ESTIMATOR_STUDY_BINDING");
        if(distributionStudy&&!factorialStudy&&(p.Variants.Any(v=>!v.Profile.CaptureOpportunityPathEvidence||!v.Profile.ReserveMarginForStopRisk)||
            p.Variants.Count(v=>v.Profile.UsePathDistributionManagement)!=1||p.Variants.Count(v=>v.Profile.RequirePathTailCapacity)!=2||
            !p.Variants.Select(v=>v.Profile.LifecycleEstimator).Order().SequenceEqual(new[]{"CENTERED_COST_CONTEXT","DISTRIBUTION_CONTEXT","DISTRIBUTION_CONTEXT","DISTRIBUTION_CONTEXT"})))
            throw new InvalidDataException("DISTRIBUTION_STUDY_ABLATION_BINDING");
        if(p.Variants.Any(v=>v.Profile.UseWitnessedPortfolioDrawdownGuard!=(riskStudy||geometryGridStudy)))
            throw new InvalidDataException("WITNESSED_RISK_STUDY_BINDING");
        if(p.Variants.Any(v=>v.Profile.PersistWitnessedPortfolioCloseUntilExecutable!=(persistentStudy||geometryGridStudy)||
            v.Profile.ReservePreventiveDrawdownHeadroom!=(geometryGridStudy||persistentStudy&&v.Profile.UsePathDistributionManagement)))
            throw new InvalidDataException("PERSISTENT_RISK_STUDY_BINDING");
        if(p.Variants.Any(v=>(v.Profile.Pav1CompetitiveForecast is "NORMALIZED_DIRECT" or "NORMALIZED_PERSISTENCE")!=persistenceGridStudy))
            throw new InvalidDataException("EARLIER_PREDICTIVE_MODE_BINDING");
        if(p.Variants.Any(v=>(v.Profile.CompetitiveTransitionHistoryBars>0)!=transitionSupportStudy))
            throw new InvalidDataException("EARLIER_TRANSITION_SUPPORT_BINDING");
        if(p.Variants.Any(v=>v.Profile.UseCausalLifecycleRefresh&&!causalRefreshStudy))
            throw new InvalidDataException("EARLIER_REFRESH_STUDY_BINDING");
        if(causalRefreshStudy)
        {
            var axes=new[]{("CENTERED_TRANSFER",true),("CENTERED_COST_CONTEXT",false),("CENTERED_COST_CONTEXT",true)}.ToHashSet();
            if(!p.Variants.Select(v=>(v.Profile.LifecycleEstimator!,v.Profile.UseCausalLifecycleRefresh)).ToHashSet().SetEquals(axes)||
                p.Variants.Any(v=>v.Profile.CompetitiveTransitionHistoryBars!=72||v.Profile.Pav1CompetitiveForecast!="NORMALIZED_DIRECT"||
                    v.Profile.DistributionTargetRanges!=2.5m||v.Profile.EconomicGeometryTimeframe!="H1"||
                    v.Profile.EconomicManagement!="TRANSITION_VALUE"||!v.Profile.ModelFundingAtPriorClosedSessionQuote||
                    !v.Profile.ReserveMarginForStopRisk)||
                p.Variants.Select(v=>v.Profile with {LifecycleEstimator="CENTERED_TRANSFER",UseCausalLifecycleRefresh=false}).Distinct().Count()!=1)
                throw new InvalidDataException("EARLIER_CAUSAL_REFRESH_AXES");
        }
        if(!regimeStudy&&!softRegimeStudy&&p.Variants.Any(v=>(v.Profile.CompetitiveOpportunitySource is not null)!=opportunitySourceStudy))
            throw new InvalidDataException("OPPORTUNITY_SOURCE_STUDY_BINDING");
        if(opportunitySourceStudy&&(!p.Variants.Select(v=>v.Profile.CompetitiveOpportunitySource).ToHashSet().SetEquals(new[]{"RANGE_RETEST","REPAIR_TURN","BOTH"})||
            p.Variants.Any(v=>v.Profile.CompetitiveTransitionHistoryBars!=72||v.Profile.Pav1CompetitiveForecast!="NORMALIZED_DIRECT"||
                v.Profile.DistributionTargetRanges!=2.5m||v.Profile.EconomicGeometryTimeframe!="H1"||
                v.Profile.LifecycleEstimator!="CENTERED_TRANSFER"||v.Profile.EconomicManagement!="TRANSITION_VALUE"||
                !v.Profile.ReserveMarginForStopRisk||!v.Profile.ModelFundingAtPriorClosedSessionQuote)||
            p.Variants.Select(v=>v.Profile with {CompetitiveOpportunitySource=null}).Distinct().Count()!=1))
            throw new InvalidDataException("EARLIER_OPPORTUNITY_SOURCE_AXES");
        if(transitionSupportStudy&&!causalRefreshStudy&&!opportunitySourceStudy&&!regimeStudy&&!softRegimeStudy)
        {
            var axes=new[]{24,72}.SelectMany(n=>new[]{"NORMALIZED_DIRECT","NORMALIZED_PERSISTENCE"}.Select(m=>(n,(string?)m))).ToHashSet();
            if(!p.Variants.Select(v=>(v.Profile.CompetitiveTransitionHistoryBars,v.Profile.Pav1CompetitiveForecast)).ToHashSet().SetEquals(axes)||
                p.Variants.Any(v=>v.Profile.DistributionTargetRanges!=2.5m||v.Profile.EconomicManagement!="TRANSITION_VALUE"||
                    v.Profile.EconomicGeometryTimeframe!="H1"||v.Profile.LifecycleEstimator!="CENTERED_TRANSFER"||
                    !v.Profile.ReserveMarginForStopRisk||!v.Profile.ModelFundingAtPriorClosedSessionQuote)||
                p.Variants.Select(v=>v.Profile with {CompetitiveTransitionHistoryBars=0,Pav1CompetitiveForecast="NORMALIZED_DIRECT"}).Distinct().Count()!=1)
                throw new InvalidDataException("EARLIER_TRANSITION_SUPPORT_AXES");
        }
        if(persistenceGridStudy&&!transitionSupportStudy)
        {
            var axes=new[]{2m,2.5m,3m}.SelectMany(t=>new[]{"NORMALIZED_DIRECT","NORMALIZED_PERSISTENCE"}.Select(m=>(t,(string?)m))).ToHashSet();
            if(!p.Variants.Select(v=>(v.Profile.DistributionTargetRanges,v.Profile.Pav1CompetitiveForecast)).ToHashSet().SetEquals(axes)||
                p.Variants.Any(v=>v.Profile.EconomicManagement!="TRANSITION_VALUE"||v.Profile.EconomicGeometryTimeframe!="H1"||
                    v.Profile.LifecycleEstimator!="CENTERED_TRANSFER"||!v.Profile.ReserveMarginForStopRisk||!v.Profile.ModelFundingAtPriorClosedSessionQuote)||
                p.Variants.Select(v=>v.Profile with {DistributionTargetRanges=2.5m,Pav1CompetitiveForecast="DIRECT"}).Distinct().Count()!=1)
                throw new InvalidDataException("EARLIER_PREDICTIVE_PERSISTENCE_AXES");
        }
        if(!regimeStudy&&p.Variants.Any(v=>(v.Profile.CompetitiveReverseNaturalTarget||v.Profile.CompetitiveV33TargetRanges!=0m)!=familyGeometryStudy))
            throw new InvalidDataException("EARLIER_FAMILY_GEOMETRY_STUDY_BINDING");
        if(familyGeometryStudy&&!regimeStudy)
        {
            var axes=new[]{(true,0m),(false,2m),(true,2m)}.ToHashSet();
            if(!p.Variants.Select(v=>(v.Profile.CompetitiveReverseNaturalTarget,v.Profile.CompetitiveV33TargetRanges)).ToHashSet().SetEquals(axes)||
                p.Variants.Any(v=>v.Profile.Pav1CompetitiveForecast!="DIRECT"||v.Profile.DistributionTargetRanges!=2.5m||
                    v.Profile.LifecycleEstimator!="CENTERED_TRANSFER"||!v.Profile.ModelFundingAtPriorClosedSessionQuote||!v.Profile.ReserveMarginForStopRisk)||
                p.Variants.Select(v=>v.Profile with {CompetitiveReverseNaturalTarget=false,CompetitiveV33TargetRanges=0m}).Distinct().Count()!=1)
                throw new InvalidDataException("EARLIER_FAMILY_GEOMETRY_AXES");
        }
        if(geometryGridStudy&&!persistenceGridStudy&&!familyGeometryStudy)
        {
            var axes=new[]{2m,2.5m,3m}.SelectMany(t=>new[]{"TRANSITION_VALUE",NativeEconomicMechanisms.MonetaryReduce}.Select(m=>(t,(string?)m))).ToHashSet();
            if(!p.Variants.Select(v=>(v.Profile.DistributionTargetRanges,v.Profile.EconomicManagement)).ToHashSet().SetEquals(axes)||
                p.Variants.Any(v=>v.Profile.Pav1CompetitiveForecast!="DIRECT"||v.Profile.LifecycleEstimator!="CENTERED_TRANSFER"||!v.Profile.ReserveMarginForStopRisk||!v.Profile.ModelFundingAtPriorClosedSessionQuote)||
                p.Variants.Select(v=>v.Profile with {DistributionTargetRanges=2.5m,EconomicManagement="TRANSITION_VALUE"}).Distinct().Count()!=1)
                throw new InvalidDataException("EARLIER_FUNDED_GEOMETRY_GRID_BINDING");
        }
        if(p.Variants.Any(v=>(v.Profile.CaptureRegimeTransitionContext||v.Profile.UseRegimeTransitionPayoff||v.Profile.UseMarginalCoMovementAllocation)&&!regimeStudy&&!softRegimeStudy))
            throw new InvalidDataException("REGIME_COMPLEMENTARITY_STUDY_BINDING");
        if(p.Variants.Any(v=>(v.Profile.SoftRegimeMode is not null)!=softRegimeStudy))
            throw new InvalidDataException("SOFT_REGIME_STUDY_BINDING");
        if(softRegimeStudy&&(!p.Variants.Select(v=>v.Profile.SoftRegimeMode).ToHashSet().SetEquals(new[]{"FAST","ALL"})||
            p.Variants.Any(v=>!v.Profile.CaptureRegimeTransitionContext||!v.Profile.UseRegimeTransitionPayoff||
                v.Profile.UseMarginalCoMovementAllocation||v.Profile.CompetitiveOpportunitySource!="BOTH"||
                v.Profile.CompetitiveTransitionHistoryBars!=72||v.Profile.Pav1CompetitiveForecast!="NORMALIZED_DIRECT"||
                v.Profile.LifecycleEstimator!="CENTERED_TRANSFER"||v.Profile.EconomicManagement!="TRANSITION_VALUE"||
                v.Profile.DistributionTargetRanges!=2.5m||!v.Profile.ReservePreventiveDrawdownHeadroom||
                !v.Profile.ReserveMarginForStopRisk||!v.Profile.ModelFundingAtPriorClosedSessionQuote)||
            p.Variants.Select(v=>v.Profile with {SoftRegimeMode=null}).Distinct().Count()!=1))
            throw new InvalidDataException("SOFT_REGIME_MONETARY_AXES");
        if(regimeStudy)
        {
            var axes=Enumerable.Range(1,7).Select(i=>((i&1)!=0,(i&2)!=0,(i&4)!=0)).ToHashSet();
            if(!p.Variants.Select(v=>(v.Profile.UseRegimeTransitionPayoff,v.Profile.UseMarginalCoMovementAllocation,
                    v.Profile.CompetitiveReverseNaturalTarget)).ToHashSet().SetEquals(axes)||
                p.Variants.Any(v=>!v.Profile.CaptureRegimeTransitionContext||v.Profile.CompetitiveOpportunitySource!="BOTH"||
                    v.Profile.CompetitiveTransitionHistoryBars!=72||v.Profile.Pav1CompetitiveForecast!="NORMALIZED_DIRECT"||
                    v.Profile.CompetitiveV33TargetRanges!=(v.Profile.CompetitiveReverseNaturalTarget?2m:0m)||
                    v.Profile.LifecycleEstimator!="CENTERED_TRANSFER"||v.Profile.EconomicManagement!="TRANSITION_VALUE"||
                    v.Profile.DistributionTargetRanges!=2.5m||!v.Profile.ReservePreventiveDrawdownHeadroom||
                    !v.Profile.ReserveMarginForStopRisk||!v.Profile.ModelFundingAtPriorClosedSessionQuote)||
                p.Variants.Select(v=>v.Profile with {UseRegimeTransitionPayoff=false,UseMarginalCoMovementAllocation=false,
                    CompetitiveReverseNaturalTarget=false,CompetitiveV33TargetRanges=0m}).Distinct().Count()!=1)
                throw new InvalidDataException("REGIME_COMPLEMENTARITY_FACTORIAL_AXES");
        }
        if(!ridgeStudy&&p.Variants.Any(v=>v.Profile.RecoveredRidgeHorizons!=0))
            throw new InvalidDataException("RIDGE_FAMILIES_REQUIRE_NEW_STUDY");
        if(!estateStudy&&p.Variants.Any(v=>v.Profile.IncludeRecoveredEconomicFamilies))
            throw new InvalidDataException("RECOVERED_FAMILIES_REQUIRE_NEW_STUDY");
        if(p.Variants.Any(v=>v.Profile.UseMechanismOpportunityObservationClock!=mechanismObserverStudy))
            throw new InvalidDataException("MECHANISM_OBSERVER_STUDY_BINDING");
        if(p.Variants.Any(v=>v.Profile.UseRotatingOpportunityObservationClock!=rotatingObserverStudy))
            throw new InvalidDataException("ROTATING_OBSERVER_STUDY_BINDING");
        if(p.Variants.Any(v=>v.Profile.UseFundedAdmissionCalibration!=fundedFeedbackStudy))
            throw new InvalidDataException("FUNDED_ADMISSION_CALIBRATION_STUDY_BINDING");
        if(p.Variants.Any(v=>v.Profile.UseResourceFrontierAllocation!=resourceStudy))
            throw new InvalidDataException("RESOURCE_FRONTIER_STUDY_BINDING");
        if(estateStudy)
        {
            var expected=resourceStudy?new (string Id,bool Recovery,string? Estimator,decimal Target,int Ridge)[]{
                (mechanismObserverStudy?"MECHANISM_OBSERVER_DISTRIBUTION":rotatingObserverStudy?"ROTATING_OBSERVER_DISTRIBUTION":fundedFeedbackStudy?"FUNDED_ADMISSION_CALIBRATION":"RESOURCE_FRONTIER_DISTRIBUTION",true,"DISTRIBUTION_CONTEXT",2.5m,0)}:commonAsymmetryStudy?new (string Id,bool Recovery,string? Estimator,decimal Target,int Ridge)[]{
                ("COMMON_ASYMMETRIC_MANAGEMENT",true,"HIERARCHICAL_CONTEXT",2.5m,0)}:transferStudy?new (string Id,bool Recovery,string? Estimator,decimal Target,int Ridge)[]{
                ("HIERARCHICAL_COST_TRANSFER",true,"HIERARCHICAL_COST_TRANSFER",2.5m,0)}:hierarchyStudy?new (string Id,bool Recovery,string? Estimator,decimal Target,int Ridge)[]{
                ("HIERARCHICAL_CONTEXT",true,"HIERARCHICAL_CONTEXT",2.5m,0)}:
                matchedStudy?new (string Id,bool Recovery,string? Estimator,decimal Target,int Ridge)[]{
                ("MATCHED_CONTEXT",true,"MATCHED_CONTEXT",2.5m,0),
                ("MATCHED_CONTEXT_PEER",true,"MATCHED_CONTEXT_PEER",2.5m,0)}:
                ridgeStudy?new (string Id,bool Recovery,string? Estimator,decimal Target,int Ridge)[]{
                ("RECOVERED_CONTROL",true,"CENTERED_COST_CONTEXT",2.5m,0),
                ("RIDGE_30_COMPETITION",true,"CENTERED_COST_CONTEXT",2.5m,1),
                ("RIDGE_60_COMPETITION",true,"CENTERED_COST_CONTEXT",2.5m,2),
                ("RIDGE_30_60_COMPETITION",true,"CENTERED_COST_CONTEXT",2.5m,3)}:
                new (string Id,bool Recovery,string? Estimator,decimal Target,int Ridge)[]{("ORIGINAL_FAMILIES",false,"CENTERED_COST_CONTEXT",2.5m,0),
                ("RECOVERED_FAMILIES",true,"CENTERED_COST_CONTEXT",2.5m,0),
                ("RECOVERED_TARGET_15",true,"CENTERED_COST_CONTEXT",1.5m,0),
                ("RECOVERED_DISTRIBUTION",true,"DISTRIBUTION_CONTEXT",2.5m,0)};
            if(valuationRegistryPath is null||!input.ExtendedEconomicContext||
                !p.Variants.Select(v=>(v.Id,v.Profile.IncludeRecoveredEconomicFamilies,v.Profile.LifecycleEstimator,
                    v.Profile.DistributionTargetRanges,v.Profile.RecoveredRidgeHorizons)).SequenceEqual(expected)||
                p.Variants.Any(v=>v.Profile.UseCompetitiveAsymmetricManagement!=commonAsymmetryStudy||!v.Profile.CaptureOpportunityPathEvidence||!v.Profile.ReserveMarginForStopRisk||
                    !v.Profile.UsePathDistributionManagement||v.Profile.Pav1CompetitiveForecast is not null||v.Profile.RequirePathTailCapacity)||
                p.Variants.Select(v=>v.Profile with {IncludeRecoveredEconomicFamilies=false,RecoveredRidgeHorizons=0,LifecycleEstimator=null,
                    DistributionTargetRanges=2.5m}).Distinct().Count()!=1)
                throw new InvalidDataException("ESTATE_COMMON_BOOK_PROFILE_BINDING");
        }
        else if(riskStudy)
        {
            var expected=new (string Id,string? Estimator,bool Management,string? Pav1,decimal Target)[]
            {
                ("CENTERED_GUARD","CENTERED_COST_CONTEXT",false,null,2.5m),
                ("CENTERED_MANAGEMENT_GUARD","CENTERED_COST_CONTEXT",true,null,2.5m),
                ("DISTRIBUTION_GUARD","DISTRIBUTION_CONTEXT",false,null,2.5m),
                ("DISTRIBUTION_MANAGEMENT_GUARD","DISTRIBUTION_CONTEXT",true,null,2.5m),
                ("PAV1_DIRECT_GUARD","CENTERED_COST_CONTEXT",false,"DIRECT",2.5m),
                ("PAV1_DIRECT_MANAGEMENT_GUARD","CENTERED_COST_CONTEXT",true,"DIRECT",2.5m),
                ("DISTRIBUTION_MANAGEMENT_TARGET_15","DISTRIBUTION_CONTEXT",true,null,1.5m),
                ("PAV1_DIRECT_MANAGEMENT_TARGET_15","CENTERED_COST_CONTEXT",true,"DIRECT",1.5m)
            };
            if(valuationRegistryPath is null||
                !p.Variants.Select(v=>(v.Id,v.Profile.LifecycleEstimator,v.Profile.UsePathDistributionManagement,
                    v.Profile.Pav1CompetitiveForecast,v.Profile.DistributionTargetRanges)).SequenceEqual(expected)||
                p.Variants.Any(v=>!v.Profile.CaptureOpportunityPathEvidence||!v.Profile.ReserveMarginForStopRisk||v.Profile.RequirePathTailCapacity)||
                p.Variants.Select(v=>v.Profile with {LifecycleEstimator=null,UsePathDistributionManagement=false,
                    Pav1CompetitiveForecast=null,DistributionTargetRanges=2.5m,ReservePreventiveDrawdownHeadroom=false}).Distinct().Count()!=1)
                throw new InvalidDataException("WITNESSED_RISK_GEOMETRY_PROFILE_BINDING");
        }
        else if(factorialStudy)
        {
            var expected=new (string Id,string? Estimator,bool Tail,bool Management,string? Pav1)[]
            {
                ("CENTERED_CONTROL","CENTERED_COST_CONTEXT",false,false,null),
                ("CENTERED_MANAGEMENT","CENTERED_COST_CONTEXT",false,true,null),
                ("DISTRIBUTION_CONTEXT","DISTRIBUTION_CONTEXT",false,false,null),
                ("DISTRIBUTION_MANAGEMENT","DISTRIBUTION_CONTEXT",false,true,null),
                ("DISTRIBUTION_TAIL","DISTRIBUTION_CONTEXT",true,false,null),
                ("DISTRIBUTION_TAIL_MANAGEMENT","DISTRIBUTION_CONTEXT",true,true,null),
                ("PAV1_DIRECT_CONTROL","CENTERED_COST_CONTEXT",false,false,"DIRECT"),
                ("PAV1_DIRECT_MANAGEMENT","CENTERED_COST_CONTEXT",false,true,"DIRECT")
            };
            if(valuationRegistryPath is null||
                !p.Variants.Select(v=>(v.Id,v.Profile.LifecycleEstimator,v.Profile.RequirePathTailCapacity,
                    v.Profile.UsePathDistributionManagement,v.Profile.Pav1CompetitiveForecast)).SequenceEqual(expected)||
                p.Variants.Any(v=>!v.Profile.CaptureOpportunityPathEvidence||!v.Profile.ReserveMarginForStopRisk)||
                p.Variants.Select(v=>v.Profile with {LifecycleEstimator=null,RequirePathTailCapacity=false,
                    UsePathDistributionManagement=false,Pav1CompetitiveForecast=null}).Distinct().Count()!=1)
                throw new InvalidDataException("MANAGEMENT_FACTORIAL_PROFILE_BINDING");
        }
        }
        Directory.CreateDirectory(directory);
        string scenario=EerHash(planHash+"|"+FormattableString.Invariant($"{stress:G29}"));
        Progress("BUILD_EVIDENCE",force:true);
        EerProtectionTape tape;
        using(NativeEconomicProfiler.Measure("replay.protection_restore"))
            tape=new EerProtectionTape(protectionDirectory);
        using var tapeLifetime=tape;
        NativeReusableValuationRegistry? registry;
        using(NativeEconomicProfiler.Measure("replay.valuation_registry_restore"))
            registry=LoadValuationRegistry(valuationRegistryPath);
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,MinimumFundingHorizonMs=(distributionStudy||geometryGridStudy)?3_600_000L:(multibarStudy||adaptiveStudy)?1_800_000L:boundaryStudy?900_000L:0L,
            CaptureHoldingValuationGaps=multibarStudy||adaptiveStudy||distributionStudy||geometryGridStudy,RecoverFreshHoldingMarks=controlledRecencyStudy||distributionStudy||geometryGridStudy,
            CaptureBetweenDecisionValuationGaps=controlledRecencyStudy||distributionStudy||geometryGridStudy,
            RecoverFreshRegistryHoldingMarks=factorialStudy,
            HeldRegistry=registry,UseRecoveredEconomicFamilies=estateStudy};
        var streams=input.Markets.ToDictionary(m=>m.Market.Name,m=>new EerStream(m),StringComparer.Ordinal);
        var sharedObservers=new Dictionary<string,EurOpportunityObserver>(StringComparer.Ordinal);
        EurOpportunityObserver? Observer(NativeEurDevelopmentProfile profile)
        {
            if(originalFeedbackStudy)profile=profile with {CaptureOriginalDecisionMemory=false,CompactOriginalDecisionMemory=false,OriginalDecisionEpochId=null,OriginalDecisionFeedback=null};
            if(profile.SelectEconomicManagementCausally)return null;
            if(!estimatorStudy)return new(profile,scenario,stress,source,tape,streams);
            string key=profile.GeometryIdentity;
            if(!sharedObservers.TryGetValue(key,out var observer))
                sharedObservers.Add(key,observer=new(profile,scenario,stress,source,tape,streams));
            return observer;
        }
        var cases=p.Variants.Select(v=>(v.Id,Profile:v.Profile,
            Observer:Observer(v.Profile),
            Book:new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralSelect,
                fundingScenarioId:scenario,eurDevelopmentProfile:v.Profile))).ToArray();
        var cashProfile=componentFeedbackStudy?p.Variants[0].Profile with {
            CaptureOriginalDecisionMemory=false,CompactOriginalDecisionMemory=false,OriginalDecisionEpochId=null,OriginalDecisionFeedback=null}:p.Variants[0].Profile;
        var cash=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralCash,
            fundingScenarioId:scenario,eurDevelopmentProfile:cashProfile);
        (string Id,NativeUnifiedPortfolioEngine Book)[] books=cases.Select(c=>(Id:c.Id,Book:c.Book)).Append((Id:"CASH_MARKET_TIME",Book:cash)).ToArray();
        bool compactCommonBooks=Environment.GetEnvironmentVariable("MXM_ECONOMIC_COMPACT_COMMON_BOOKS")=="1";
        void TraceFootprints(string stage)
        {
            if(!compactCommonBooks)return;
            Console.WriteLine("MXM_COMMON_BOOK_RESIDENT_TRACE "+JsonSerializer.Serialize(new {Stage=stage,
                ManagedBytes=GC.GetTotalMemory(false),Protection=tape.StorageFootprint(),
                Books=books.Select(c=>new {c.Id,Trace=c.Book.HistoricalTraceFootprint()})}));
        }
        if(compactCommonBooks)foreach(var c in books)c.Book.EnableCompactCommonBookTrace();
        var fits=new List<object>();
        long lastClock=-1;
        string? resumeFrom=Environment.GetEnvironmentVariable("MXM_FACTORIAL_RESUME_FROM");
        string? stopText=Environment.GetEnvironmentVariable("MXM_FACTORIAL_STOP_AFTER_PHASE");
        if(!factorialStudy&&(resumeFrom is not null||stopText is not null))
            throw new InvalidDataException("FACTORIAL_CHECKPOINT_STUDY_REQUIRED");
        var phaseBoundaries=new List<long>{p.SelectionFrom};
        while(phaseBoundaries[^1]<p.End)
        {
            long at=phaseBoundaries[^1],next=Math.Min(at+7*HistoricalDay,p.End);
            if(at<p.EvaluationFrom&&next>p.EvaluationFrom)next=p.EvaluationFrom;
            phaseBoundaries.Add(next);
        }
        int? stopAfter=null;
        if(stopText is not null)
        {
            if(!int.TryParse(stopText,out int phase)||phase<0||phase>=phaseBoundaries.Count-1)
                throw new InvalidDataException("FACTORIAL_CHECKPOINT_STOP_PHASE");
            stopAfter=phase;
        }
        FactorialCheckpointBinding? binding=factorialStudy?new(planHash,sourceHash,
            ProtectionFingerprint(protectionDirectory),FactorialFileSha(valuationRegistryPath!),scenario,input.EngineRevision,
            Environment.GetEnvironmentVariable("GITHUB_SHA"),
            Environment.GetEnvironmentVariable("MXM_ECONOMIC_BOUNDED_NEIGHBORS")=="1",
            Environment.GetEnvironmentVariable("MXM_ECONOMIC_PAIRED_DISTRIBUTION")=="1",
            Environment.GetEnvironmentVariable("MXM_ECONOMIC_COMPACT_REGISTRY")=="1",
            Environment.GetEnvironmentVariable("MXM_ECONOMIC_COMPACT_PATH")=="1",
            Environment.GetEnvironmentVariable("MXM_ECONOMIC_STREAM_REGISTRY")=="1"):null;
        var distinctObservers=(estimatorStudy?cases.Where(x=>x.Observer is not null).GroupBy(x=>x.Observer).Select(g=>g.First()):
            cases.Where(x=>x.Observer is not null)).ToArray();
        void Observe(long from,long through,bool trade)
        {
            int clocks=0;
            string stage=trade?"PORTFOLIO_REPLAY":"MATURING_OBSERVATIONS";
            Progress(stage,from,totalBooks:books.Length,force:true);
            for(long at=from+EurOffset;at<through;at+=EurStep)
            {
                source.BeginHistoricalClock();
                Ucp1Frame frame;
                using(NativeEconomicProfiler.Measure("replay.build_frame"))
                    frame=new Ucp1Frame(at,streams.Values.Select(m=>source.Frame(m,at,scenario,stress,general:true))
                        .OfType<Ucp1MarketFrame>().ToArray());
                // Count actual calls and completed clocks, never projected work.
                marketFrames+=streams.Count;
                if(trade)
                    foreach(var c in books)
                    {
                        using(NativeEconomicProfiler.Measure("replay.book_protection"))
                            tape.Between(c.Book,at-1,source,streams,scenario,stress);
                        using(NativeEconomicProfiler.Measure("replay.book_advance"))
                            source.Advance(c.Book,frame with {Protection=tape.GridCoverage(c.Book,at)},streams,scenario,stress);
                        bookAdvances++;
                    }
                using(NativeEconomicProfiler.Measure("replay.observer_advance"))
                {
                    if(estimatorStudy){foreach(var observer in sharedObservers.Values){observer.Advance(frame);observerAdvances++;}}
                    else foreach(var c in cases)if(c.Observer is not null){c.Observer.Advance(frame);observerAdvances++;}
                }
                clocksProcessed++;lastClock=at;
                Progress(stage,at,totalBooks:books.Length);
                if(++clocks%288==0)Console.WriteLine($"COMPETITIVE_FAMILIES_PROGRESS stress={stress} at={at} trade={trade} observations={clocks}");
            }
            Progress(stage,through,totalBooks:books.Length,force:true);
        }
        void Fit(long at,bool initial)
        {
            Progress("CALIBRATE",at,totalBooks:books.Length,force:true);
            using var profile=NativeEconomicProfiler.Measure("replay.calibrate");
            int completedFits=0;
            foreach(var c in cases)
            {
                Progress("CALIBRATE_BOOK",at,completedFits,cases.Length,force:true);
                var model=c.Observer?.Export();
                if(model is null)
                {
                    var labels=cases.Where(x=>x.Observer is not null).SelectMany(x=>x.Observer!.Export().Outcomes.Select(o=>o with
                        {PositionId=o.PositionId+"/"+x.Profile.EconomicManagement,EconomicManagement=x.Profile.EconomicManagement}))
                        .OrderBy(o=>o.ClosedAt).ThenBy(o=>o.PositionId,StringComparer.Ordinal).ToArray();
                    model=new NativeEurCalibration(cases.Where(x=>x.Observer is not null).Min(x=>x.Observer!.Export().ObservationThrough),
                        GeneralSha(JsonSerializer.SerializeToUtf8Bytes(labels,Json)),labels)
                    {FundingScenarioId=scenario,OpportunitySchema=NativeUnifiedPortfolioEngine.EurGeneralSchema,
                        DevelopmentGeometry=c.Profile.GeometryIdentity,OpportunityEpisodeLabels=true};
                }
                if(model.ObservationThrough>=at||model.Outcomes.Any(x=>x.AvailableAt>=at))
                    throw new InvalidDataException("COMPETITIVE_FUTURE_CALIBRATION");
                if(initial)c.Book.LoadEurCalibration(model);else c.Book.UpdateEurResearchCalibration(model);
                calibrationFits++;calibrationLabels+=model.Outcomes.Length;completedFits++;
                Progress("CALIBRATE_BOOK_COMPLETE",at,completedFits,cases.Length,force:true);
                fits.Add(new {c.Id,AvailableBefore=at,model.ObservationThrough,Outcomes=model.Outcomes.Length,
                    ModelSha256=GeneralSha(JsonSerializer.SerializeToUtf8Bytes(model,Json)),
                    ByFamily=model.Outcomes.GroupBy(x=>new {x.Family,x.Side}).Select(g=>new
                    {g.Key.Family,g.Key.Side,Count=g.Count(),NetEur=g.Sum(x=>x.NetEur)}).ToArray()});
            }
            Progress("CALIBRATE_COMPLETE",at,cases.Length,cases.Length,force:true);
        }
        object? selection=null;
        void Checkpoint(string phase,int? phaseIndex=null)
        {
            using var profile=NativeEconomicProfiler.Measure("replay.checkpoint");
            TraceFootprints("BEFORE_CHECKPOINT");
            Progress("WRITE_CHECKPOINT",totalBooks:books.Length,force:true);
            var root=Path.Combine(directory,"checkpoints",phase);Directory.CreateDirectory(root);
            int writtenBooks=0;
            foreach(var c in books)
            {
                c.Book.WriteHistoricalEurCheckpoint(Path.Combine(root,c.Id+".json"),
                    structured:componentFeedbackStudy||originalFeedbackStudy&&Environment.GetEnvironmentVariable("MXM_ORIGINAL_DURABLE_FRONTIERS")=="1");
                Progress("WRITE_CHECKPOINT",completedBooks:++writtenBooks,totalBooks:books.Length,force:true);
            }
            int writtenObservers=0;
            foreach(var c in distinctObservers)
            {
                Console.WriteLine($"COMPETITIVE_OBSERVER_CHECKPOINT_BEGIN {stress} {phase} {c.Id}");
                Progress("WRITE_OBSERVER_CHECKPOINT",completedBooks:writtenObservers,totalBooks:distinctObservers.Length,force:true);
                c.Observer!.WriteCheckpoint(Path.Combine(root,c.Id+"-observer.json"));
                writtenObservers++;
                Console.WriteLine($"COMPETITIVE_OBSERVER_CHECKPOINT_COMPLETE {stress} {phase} {c.Id}");
            }
            if(phaseIndex is int index)
            {
                var names=books.Select(x=>x.Id+".json").Concat(distinctObservers.Select(x=>x.Id+"-observer.json"));
                var files=names.ToDictionary(x=>x,x=>FactorialFileSha(Path.Combine(root,x)),StringComparer.Ordinal);
                var saved=new FactorialCheckpointState("FACTORIAL_REPLAY_V1",binding!,index,phaseBoundaries[index],lastClock,
                    streams.ToDictionary(x=>x.Key,x=>new HistoricalStreamState(x.Value.Counts,x.Value.Availability),StringComparer.Ordinal),
                    files,fits.Select(x=>JsonSerializer.SerializeToElement(x,Json)).ToArray(),
                    selection is null?null:JsonSerializer.SerializeToElement(selection,Json),
                    source.SaveHoldingGaps(),source.FxEvidenceCounts,source.ClosedPriceWitnesses,clocksProcessed,
                    marketFrames,bookAdvances,observerAdvances,calibrationFits,calibrationLabels);
                string temporary=Path.Combine(root,"resume.json.tmp");
                using(var file=new FileStream(temporary,FileMode.Create,FileAccess.Write))
                {
                    JsonSerializer.Serialize(file,saved,Json);file.Flush(true);
                }
                File.Move(temporary,Path.Combine(root,"resume.json"),true);
            }
            Console.WriteLine($"COMPETITIVE_FAMILIES_CHECKPOINT {stress} {phase}");
            if(originalFeedbackStudy&&Environment.GetEnvironmentVariable("MXM_ORIGINAL_DURABLE_FRONTIERS")=="1")
            {
                var hook=new System.Diagnostics.ProcessStartInfo("python"){UseShellExecute=false};
                foreach(string argument in new[]{"-m","research.owner_streaming_frontier_recovery","publish","--checkpoint",root})
                    hook.ArgumentList.Add(argument);
                using var process=System.Diagnostics.Process.Start(hook)??throw new IOException("ORIGINAL_FRONTIER_PUBLICATION_START");
                process.WaitForExit();
                if(process.ExitCode!=0)throw new IOException("ORIGINAL_FRONTIER_PUBLICATION_FAILED");
            }
            Progress("CHECKPOINT_WRITTEN",totalBooks:books.Length,force:true);
        }
        long current=p.SelectionFrom;int completedPhase=0;
        string? originalLegacyRecovery=Environment.GetEnvironmentVariable("MXM_ORIGINAL_STAGE_RECOVERY_DIRECTORY");
        if(originalLegacyRecovery is not null)
        {
            if(!originalFeedbackStudy||resumeFrom is not null)throw new InvalidDataException("ORIGINAL_BOUNDARY_RECOVERY_STUDY");
            var recovery=JsonSerializer.Deserialize<OriginalLegacyBoundary>(File.ReadAllBytes(
                Path.Combine(originalLegacyRecovery,"original-stage-recovery.json")),Json)
                ??throw new InvalidDataException("ORIGINAL_BOUNDARY_RECOVERY_REQUIRED");
            int phase=phaseBoundaries.IndexOf(recovery.Through);
            var expected=books.Select(x=>x.Id+".json").Concat(distinctObservers.Select(x=>x.Id+"-observer.json"))
                .Order(StringComparer.Ordinal).ToArray();
            if(recovery.Version!="ORIGINAL_LEGACY_BOUNDARY_RECOVERY_1"||recovery.Study!=p.Study||
                recovery.OriginalRunId!="47039569231"||recovery.Stress!=stress||recovery.SourceSha256!=sourceHash||
                recovery.ProtocolSha256!=planHash||phase<1||recovery.Through>p.End||
                !expected.SequenceEqual(recovery.Files.Keys.Order(StringComparer.Ordinal)))
                throw new InvalidDataException("ORIGINAL_BOUNDARY_RECOVERY_BINDING");
            string CheckedOriginalPath(string name)
            {
                string path=Path.Combine(originalLegacyRecovery,name);
                if(FactorialFileSha(path)!=recovery.Files[name])throw new InvalidDataException("ORIGINAL_BOUNDARY_FILE_SHA");
                return path;
            }
            // Reconstruct source cursors from the authentic tape only. No book,
            // observer or economic policy is advanced over the completed prefix.
            for(long at=p.Start+EurOffset;at<recovery.Through;at+=EurStep)
            {
                source.BeginHistoricalClock();
                foreach(var stream in streams.Values)source.Frame(stream,at,scenario,stress,general:true);
            }
            long from=phaseBoundaries[phase-1];
            long clock=from+EurOffset+(recovery.Through-from-EurOffset-1)/EurStep*EurStep;
            if(recovery.Through>p.EvaluationFrom)
            {
                if(recovery.SelectionFiles is null||!books.Select(x=>x.Id+".json").Order(StringComparer.Ordinal)
                    .SequenceEqual(recovery.SelectionFiles.Keys.Order(StringComparer.Ordinal)))
                    throw new InvalidDataException("ORIGINAL_SELECTION_BOUNDARY_REQUIRED");
                long selectionClock=p.EvaluationFrom-EurStep+EurOffset;
                var recoveredSelection=new List<object>();
                foreach(var (id,book) in books)
                {
                    string path=Path.Combine(originalLegacyRecovery,"selection",id+".json");
                    if(FactorialFileSha(path)!=recovery.SelectionFiles[id+".json"])
                        throw new InvalidDataException("ORIGINAL_SELECTION_CHECKPOINT_HASH");
                    var selected=RestoreHistoricalBookFile(path,book.PolicyName,scenario,selectionClock);
                    VerifyOriginalCorePrefix(path,selected);
                    recoveredSelection.Add(new{Id=id,Result=HistoricalBook(selected,new[]{p.SelectionFrom,p.EvaluationFrom}),
                        Monetary=PavCashScore(selected,p.SelectionFrom,p.EvaluationFrom)});
                }
                selection=recoveredSelection.ToArray();
                File.WriteAllBytes(Path.Combine(directory,"selection.json"),JsonSerializer.SerializeToUtf8Bytes(selection,Json));
            }
            else if(recovery.SelectionFiles is not null)throw new InvalidDataException("ORIGINAL_UNEXPECTED_SELECTION_BOUNDARY");
            var preserved=new List<object>();
            for(int i=0;i<books.Length;i++)
            {
                var (id,old)=books[i];
                string path=CheckedOriginalPath(id+".json");
                var restored=RestoreHistoricalBookFile(path,old.PolicyName,scenario,clock);
                string prefix=VerifyOriginalCorePrefix(path,restored);
                var profile=i<cases.Length?cases[i].Profile:p.Variants[0].Profile;
                if(JsonSerializer.Serialize(restored.OriginalResearchProfile,Json)!=JsonSerializer.Serialize(profile,Json))
                    throw new InvalidDataException("ORIGINAL_BOUNDARY_PROFILE_IDENTITY");
                if(compactCommonBooks)restored.EnableCompactCommonBookTrace();
                books[i]=(id,restored);
                if(i<cases.Length){var c=cases[i];cases[i]=(c.Id,c.Profile,c.Observer,restored);}
                preserved.Add(new {Id=id,CanonicalCorePrefixSha256=prefix,Ledger=restored.ModelSummary.EventChainHash,
                    ClosedEpisodes=restored.CompleteModelTrips.Length,OriginalMemory=restored.OriginalMemoryFootprint()});
            }
            foreach(var c in distinctObservers)c.Observer!.RestoreFile(CheckedOriginalPath(c.Id+"-observer.json"),clock);
            current=recovery.Through;completedPhase=phase;lastClock=clock;
            if(current==p.EvaluationFrom)selection=books.Select(c=>new {c.Id,Result=HistoricalBook(c.Book,new[]{p.SelectionFrom,current}),
                Monetary=PavCashScore(c.Book,p.SelectionFrom,current)}).ToArray();
            File.WriteAllBytes(Path.Combine(directory,"original-boundary-recovery.json"),JsonSerializer.SerializeToUtf8Bytes(new
            {Recovery=recovery,RuntimeRevision=Environment.GetEnvironmentVariable("GITHUB_SHA"),Preserved=preserved,
                FinancialAndOriginalReceiptPrefixPreserved=true,PoliciesAdvancedBeforeBoundary=0,
                SourceFramesPrimedWithoutPolicies=true,EarlierFitDetailsRemainInParentCheckpoints=true,
                SourceHeldGapDiagnosticCountersIncludeContinuationOnly=true,Orders=0,CloudActivated=false},Json));
            if(current<p.End)Fit(current,false);
            Progress("ORIGINAL_BOUNDARY_RESTORED_NO_POLICY_PREFIX_REPLAY",current,totalBooks:books.Length,force:true);
        }
        else if(resumeFrom is not null)
        {
            Progress("RESTORE_FACTORIAL_CHECKPOINT",force:true);
            using var restoreProfile=NativeEconomicProfiler.Measure("replay.factorial_restore");
            using var file=File.OpenRead(resumeFrom);
            var saved=JsonSerializer.Deserialize<FactorialCheckpointState>(file,Json)
                ??throw new InvalidDataException("FACTORIAL_CHECKPOINT_REQUIRED");
            int phase=saved.Phase;
            if(saved.Version!="FACTORIAL_REPLAY_V1"||saved.Binding!=binding||phase<0||
                phase>=phaseBoundaries.Count-1||saved.Through!=phaseBoundaries[phase]||
                saved.Fits.Length!=cases.Length*(phase+1)||saved.Streams.Count!=streams.Count||
                saved.Selection.HasValue!=(saved.Through>=p.EvaluationFrom))
                throw new InvalidDataException("FACTORIAL_CHECKPOINT_BINDING");
            long from=phase==0?p.Start:phaseBoundaries[phase-1];
            long expectedClock=from+EurOffset+(saved.Through-from-EurOffset-1)/EurStep*EurStep;
            if(saved.LastClock!=expectedClock||saved.LastClock>=saved.Through)
                throw new InvalidDataException("FACTORIAL_CHECKPOINT_CLOCK");
            string root=Path.GetDirectoryName(Path.GetFullPath(resumeFrom))!;
            var expectedFiles=books.Select(x=>x.Id+".json").Concat(distinctObservers.Select(x=>x.Id+"-observer.json"))
                .Order(StringComparer.Ordinal).ToArray();
            if(!saved.Files.Keys.Order(StringComparer.Ordinal).SequenceEqual(expectedFiles))
                throw new InvalidDataException("FACTORIAL_CHECKPOINT_FILES");
            string CheckedPath(string name)
            {
                string path=Path.Combine(root,name);
                if(FactorialFileSha(path)!=saved.Files[name])throw new InvalidDataException("FACTORIAL_CHECKPOINT_FILE_SHA");
                return path;
            }
            foreach(var (id,stream) in streams)
            {
                var state=saved.Streams[id];
                if(state.Availability.Keys.Any(at=>at>saved.LastClock))
                    throw new InvalidDataException("FACTORIAL_CHECKPOINT_STREAM_CLOCK");
                stream.Counts=state.Counts;stream.Availability=state.Availability;
            }
            long bookClock=phase==0?-1:saved.LastClock;
            for(int i=0;i<books.Length;i++)
            {
                var (id,book)=books[i];
                var restored=RestoreHistoricalBookFile(CheckedPath(id+".json"),book.PolicyName,scenario,bookClock,phase==0?saved.Through:null);
                if(compactCommonBooks)restored.EnableCompactCommonBookTrace();
                books[i]=(id,restored);
                if(i<cases.Length)
                {
                    var old=cases[i];cases[i]=(old.Id,old.Profile,old.Observer,restored);
                }
            }
            foreach(var c in distinctObservers)
            {
                c.Observer!.RestoreFile(CheckedPath(c.Id+"-observer.json"),saved.LastClock);
            }
            source.RestoreHoldingGaps(saved.HoldingGaps,saved.LastClock);
            foreach(var (key,value) in saved.FxCounts)source.FxEvidenceCounts.Add(key,value);
            foreach(var (key,value) in saved.ClosedWitnesses)source.ClosedPriceWitnesses.Add(key,value);
            fits.AddRange(saved.Fits.Select(x=>(object)x));
            selection=saved.Selection.HasValue?(object)saved.Selection.Value:null;
            completedPhase=phase;current=saved.Through;lastClock=saved.LastClock;
            clocksProcessed=saved.Clocks;marketFrames=saved.MarketFrames;bookAdvances=saved.BookAdvances;
            observerAdvances=saved.ObserverAdvances;calibrationFits=saved.CalibrationFits;calibrationLabels=saved.CalibrationLabels;
            if(stopAfter.HasValue&&stopAfter.Value<=completedPhase)
                throw new InvalidDataException("FACTORIAL_CHECKPOINT_STOP_NOT_FORWARD");
            TraceFootprints("RESTORED");
            Progress("FACTORIAL_CHECKPOINT_RESTORED",current,totalBooks:books.Length,force:true);
        }
        else
        {
            Observe(p.Start,p.SelectionFrom,false);
            Fit(p.SelectionFrom,true);
            if(factorialStudy)
            {
                Checkpoint(current.ToString(System.Globalization.CultureInfo.InvariantCulture),0);
                if(stopAfter==0)return 0;
            }
        }
        while(current<p.End)
        {
            long next=phaseBoundaries[completedPhase+1];
            Observe(current,next,true);
            if(next==p.EvaluationFrom)
            {
                selection=books.Select(c=>new {c.Id,Result=HistoricalBook(c.Book,new[]{p.SelectionFrom,next}),
                    Monetary=PavCashScore(c.Book,p.SelectionFrom,next)}).ToArray();
                File.WriteAllBytes(Path.Combine(directory,"selection.json"),JsonSerializer.SerializeToUtf8Bytes(selection,Json));
            }
            completedPhase++;
            if(factorialStudy)
            {
                current=next;
                // Save after calibration, so restarting never fits an already completed boundary.
                if(current<p.End)Fit(current,false);
                Checkpoint(current.ToString(System.Globalization.CultureInfo.InvariantCulture),completedPhase);
                if(stopAfter==completedPhase)return 0;
            }
            else
            {
                Checkpoint(next.ToString(System.Globalization.CultureInfo.InvariantCulture));
                current=next;
                if(current<p.End)Fit(current,false);
            }
        }
        if(selection is null)throw new InvalidDataException("COMPETITIVE_SELECTION_NOT_CAPTURED");
        if(componentFeedbackStudy)WriteComponentStageEvidence(books,directory,p.EvaluationFrom,p.End);
        else if(originalFeedbackStudy)WriteOriginalStageEvidence(books,directory,p.EvaluationFrom,p.End);
        if(boundaryStudy)File.WriteAllBytes(Path.Combine(directory,"boundary-forecast-diagnostics.json"),
            JsonSerializer.SerializeToUtf8Bytes(books.Select(c=>new {c.Id,Forecasts=c.Book.BoundaryForecastDiagnostics()}).ToArray(),Json));
        if(multibarStudy||adaptiveStudy||distributionStudy||geometryGridStudy)File.WriteAllBytes(Path.Combine(directory,"holding-valuation-gaps.json"),
            JsonSerializer.SerializeToUtf8Bytes(source.HoldingValuationGapReport(),Json));
        if(controlledRecencyStudy)File.WriteAllBytes(Path.Combine(directory,"held-mark-evidence-counts.json"),
            JsonSerializer.SerializeToUtf8Bytes(source.FxEvidenceCounts,Json));
        if(persistentStudy||geometryGridStudy)WritePersistentRiskAudit(books,directory);
        if(hierarchyStudy||transferStudy||commonAsymmetryStudy)File.WriteAllBytes(Path.Combine(directory,"hierarchical-fit-diagnostics.json"),
            JsonSerializer.SerializeToUtf8Bytes(cases.Select(c=>new {c.Id,Fit=c.Book.HierarchicalOpportunityReceipt()}).ToArray(),Json));
        if(resourceStudy)File.WriteAllBytes(Path.Combine(directory,"resource-frontier-evidence.json"),
            JsonSerializer.SerializeToUtf8Bytes(books.Select(c=>new {c.Id,Rows=c.Book.EurOpportunityReceipts
                .Where(x=>x.ResourceAllocation is not null).Select(x=>new {x.At,x.Symbol,x.Family,x.Side,x.Units,
                    x.KnownRoundTripCostEur,x.NextManagementFundingCeilingEur,x.ReservedRiskEur,x.Payoff,x.ResourceAllocation})}).ToArray(),Json));
        if(fundedFeedbackStudy)File.WriteAllBytes(Path.Combine(directory,"funded-fill-forecast-evidence.json"),
            JsonSerializer.SerializeToUtf8Bytes(books.Select(c=>new {c.Id,Rows=c.Book.CompleteModelTrips
                .Where(x=>x.EconomicEntry?.FundedFillForecast is not null).Select(x=>new {x.PositionId,x.Symbol,x.Family,x.Side,
                    x.OpenAt,x.CloseAt,x.Units,Entry=x.EconomicEntry})}).ToArray(),Json));
        var result=new {p.Study,p.Exposure,Stress=stress,SourceSha256=sourceHash,ProtocolSha256=planHash,
            input.EvidenceManifestSha256,Selection=selection,Fits=fits,
            CommonBooks=books.Select(c=>new {c.Id,Result=HistoricalBook(c.Book,new[]{p.SelectionFrom,p.EvaluationFrom,p.End}),
                HeldOutMonetary=PavCashScore(c.Book,p.EvaluationFrom,p.End),
                Details=EconomicStudyDetails(c.Book,source,streams)}).ToArray(),
            SourceAvailability=streams.Values.Select(s=>new {s.Source.Market.Name,s.Counts}).ToArray(),
            ObserverReceipts=(estimatorStudy?cases.Where(c=>c.Observer is not null).GroupBy(c=>c.Observer).Select(g=>g.First()):
                cases.Where(c=>c.Observer is not null)).Select(c=>new {c.Id,Report=c.Observer!.Report()}).ToArray(),
            SharedPortfolioEvaluations=books.Length,SharedCapitalEur=300,
            Scope=estateStudy?"RECOVERED_FAMILIES_AND_CONTROLS_IN_ONE_COMMON_BOOK; CAUSAL_FULL_ESTATE_HISTORY; WEEKLY_WALK_FORWARD":"SEVEN_FAMILY_COMPETITION_IN_EACH_COMMON_BOOK; HOURLY_CAUSAL_SHADOW_LABELS; WEEKLY_WALK_FORWARD",
            OriginalResultsModified=false,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            IndependentConfirmationCertified=false,EconomicPromotionCertified=false};
        File.WriteAllBytes(Path.Combine(directory,"result.json"),JsonSerializer.SerializeToUtf8Bytes(result,Json));
        Progress("SCENARIO_COMPLETE",p.End,books.Length,books.Length,force:true);
        if(NativeEconomicProfiler.Enabled)
            Console.WriteLine("MXM_ECONOMIC_PROFILE "+JsonSerializer.Serialize(NativeEconomicProfiler.Snapshot()));
        return 0;
    }
}
