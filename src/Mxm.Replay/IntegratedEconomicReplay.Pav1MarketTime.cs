using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record PavMarketVariant(string Id,int UniverseCount,NativeEurDevelopmentProfile Profile,NativeEurCalibrationOutcome[]? ArchivedOutcomes=null);
    sealed record PavMarketPlan(string Study,string Exposure,string SourceProtocolSha256,string EvidenceManifestSha256,
        long Start,long SelectionFrom,long EvaluationFrom,long End,decimal[] Stresses,string[] OriginalInstruments,
        PavMarketVariant[] Variants);
    sealed record PavMarketCase(PavMarketVariant Variant,NativeUnifiedPortfolioEngine Book,EerEvidence Source,
        Dictionary<string,EerStream> Streams,string Scenario);

    // A settled conditional score is not a continuous price-path certificate.
    sealed record PavObservedPath(int SampledRows,int UnknownEquityRows,int ClosedEpisodes,
        int ClosedEpisodesCrossedUnknownHistory,bool AllSampledEquityKnown,bool AllClosedEpisodePathsKnown,
        long? PriorSampleAt,long? EndSampleAt,decimal? PriorConditionalEquityEur,
        decimal? EndConditionalEquityEur,decimal? ObservedBoundaryConditionalEquityDeltaEur);
    static PavObservedPath PavPathEvidence(Ucp1CurvePoint[] path,long from,long through,int closed,int crossed)
    {
        if(from>=through||crossed<0||crossed>closed)throw new InvalidDataException("PAV_PATH_DOMAIN");
        var samples=path.Where(x=>x.At>=from&&x.At<through).ToArray();
        int unknown=samples.Count(x=>x.EquityEur is null);
        var prior=path.LastOrDefault(x=>x.At<from);
        var end=samples.LastOrDefault();
        decimal? a=prior?.FundingCapital?.ConditionalEquityEur,b=end?.FundingCapital?.ConditionalEquityEur;
        return new(samples.Length,unknown,closed,crossed,samples.Length>0&&unknown==0,
            closed>0&&crossed==0,prior?.At,end?.At,a,b,b-a);
    }
    static void VerifyPavPathEvidence()
    {
        Ucp1CurvePoint[] curve={new(10,300m,300m,0m,0,0,0),new(20,300m,null,0m,1,0,0),
            new(30,310m,310m,0m,0,0,1),new(40,310m,310m,0m,0,0,1)};
        var broken=PavPathEvidence(curve,20,40,1,1);
        var sampled=PavPathEvidence(curve,30,40,1,0);
        var empty=PavPathEvidence(curve,41,50,0,0);
        if(broken.SampledRows!=2||broken.UnknownEquityRows!=1||broken.AllSampledEquityKnown||
            broken.AllClosedEpisodePathsKnown||broken.PriorSampleAt!=10||broken.EndSampleAt!=30||
            !sampled.AllSampledEquityKnown||!sampled.AllClosedEpisodePathsKnown||
            empty.AllSampledEquityKnown||empty.AllClosedEpisodePathsKnown||
            broken.ObservedBoundaryConditionalEquityDeltaEur is not null)
            throw new InvalidDataException("PAV_PATH_EVIDENCE_FIXTURE");
        bool badDomain=false;try{PavPathEvidence(curve,40,20,0,0);}catch(InvalidDataException){badDomain=true;}
        if(!badDomain)throw new InvalidDataException("PAV_PATH_BAD_DOMAIN_ACCEPTED");
        bool badCrossed=false;try{PavPathEvidence(curve,20,40,1,2);}catch(InvalidDataException){badCrossed=true;}
        if(!badCrossed)throw new InvalidDataException("PAV_PATH_BAD_CROSSED_ACCEPTED");
    }

    static object PavCashScore(NativeUnifiedPortfolioEngine book,long from,long through)
    {
        var trips=book.CompleteModelTrips.Where(t=>t.CloseAt>=from&&t.CloseAt<through).ToArray();
        var settled=book.ReconciledModelEpisodes.Where(e=>e.AvailableAt<through).ToDictionary(e=>e.PositionId);
        decimal? Net(IEnumerable<Ucp1Episode> rows)
        {
            decimal n=0m;
            foreach(var t in rows)
            {if(settled.GetValueOrDefault(t.PositionId)?.Evidence.ClosedNetEur is not decimal value)return null;n+=value;}
            return n;
        }
        var daily=Enumerable.Range(0,(int)((through-from)/HistoricalDay)).Select(i=>
        {
            long day=from+i*HistoricalDay;
            var closed=trips.Where(t=>t.CloseAt>=day&&t.CloseAt<day+HistoricalDay).ToArray();
            return new {Day=day,Closed=closed.Length,GrossEur=closed.Sum(t=>t.GrossEur),NetEur=Net(closed)};
        }).ToArray();
        var days=daily.Where(d=>d.NetEur.HasValue).Select(d=>d.NetEur!.Value).ToArray();
        decimal? net=Net(trips),mean=days.Length>0?days.Average():null;
        decimal? lower=days.Length>1?mean!.Value-1.645m*(decimal)Math.Sqrt(days.Sum(d=>Math.Pow((double)(d-mean.Value),2))/
            (days.Length*(days.Length-1d))):null;
        var path=book.CommonBookEquityPath;
        var observed=PavPathEvidence(path,from,through,trips.Length,trips.Count(t=>t.CrossedUnknownHistory));
        var terminal=path.LastOrDefault()?.FundingCapital;
        decimal? capitalGain=terminal?.ConditionalEquityEur-300m;
        bool fullyKnown=net.HasValue&&daily.All(d=>d.NetEur.HasValue)&&capitalGain.HasValue&&book.FundingExposureSnapshot().All(w=>w.ExactInLedger);
        decimal? score=fullyKnown&&trips.Length>0&&lower.HasValue?Math.Min(lower.Value,
            Math.Min(net!.Value,capitalGain!.Value)/Math.Max(1m,daily.Length)):null;
        return new {Closed=trips.Length,GrossEur=trips.Sum(t=>t.GrossEur),NetEur=net,Daily=daily,
            Days=daily.Length,KnownDays=days.Length,MeanDailyClosedNetEur=mean,DailyClosedNetLowerEur=lower,
            TerminalConditionalEquityGainEur=capitalGain,UnresolvedWindows=book.FundingExposureSnapshot().Count(w=>!w.ExactInLedger),
            Score=score,FullyKnownConditionalMonetaryEvidence=fullyKnown,
            // Legacy score and field remain unchanged for frozen comparator compatibility.
            ConditionalScoreScope="CLOSED_SETTLEMENT_AND_WHOLE_BOOK_LAST_CONDITIONAL_EQUITY_AND_FUNDING_ONLY",
            WholeBookLastConditionalEquityGainFromInitialCapitalEur=capitalGain,
            ObservedPath=observed,ObservedPathInfluencesConditionalScore=false,ContinuousMonetaryEvidenceCertified=false,
            Limitation="RESEARCH_ONLY_DAY_CLUSTER_STATISTIC; NO_INDEPENDENT_CONFIRMATION; TERMINAL_EQUITY_INCLUDES_OPEN_HOLDINGS; NOT_PERIOD_INCREMENT_OR_CONTINUOUS_CERTIFICATE"};
    }

    public static int RunPavMarketTime(string protocolPath,string sourcePath,string directory,string protectionDirectory,string stressText,bool monetaryReduceStudy=false,bool standaloneEstateStudy=false,string? valuationRegistryPath=null,NativeResearchInterruptionSchedule? interruptions=null)
    {
        var planBytes=File.ReadAllBytes(protocolPath);
        var p=JsonSerializer.Deserialize<PavMarketPlan>(planBytes,Json)!;
        EerInput input;
        using(var stream=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(stream,Json)!;
        int fullCount=input.Markets.Length,originalCount=p.OriginalInstruments.Length;
        bool stageInfoStudy=standaloneEstateStudy&&p.Study=="MONETARY_STAGE_SPECIFIC_INFORMATION_1";
        bool captureInformationStudy=standaloneEstateStudy&&p.Study=="MONETARY_CAPTURE_INFORMATION_ABLATION_1";
        bool productiveRepairStudy=standaloneEstateStudy&&p.Study=="MONETARY_MULTISCALE_REPAIR_PRODUCTIVITY_1";
        bool attributionStudy=standaloneEstateStudy&&p.Study=="MONETARY_RELATIONAL_ATTRIBUTION_1";
        bool relationalStudy=attributionStudy||standaloneEstateStudy&&p.Study=="MONETARY_RELATIONAL_COMMON_ADMISSION_1";
        bool componentStudy=relationalStudy||standaloneEstateStudy&&p.Study=="MONETARY_COMMON_FAMILY_COMPONENTS_1";
        bool dualRepairStudy=standaloneEstateStudy&&p.Study=="MONETARY_EXPLICIT_HORIZON_ROBUST_REPAIR_1";
        bool familyBarrierStudy=standaloneEstateStudy&&p.Study=="MONETARY_FAMILY_CONDITIONED_BARRIER_1";
        bool focusedEstateStudy=standaloneEstateStudy&&p.Study=="MONETARY_STANDALONE_PAV1_FACTORIAL_1";
        bool trajectoryGeometryStudy=standaloneEstateStudy&&p.Study=="MONETARY_TRAJECTORY_GEOMETRY_1";
        bool rangeSourceStudy=standaloneEstateStudy&&p.Study=="MONETARY_RANGE_SOURCE_GEOMETRY_1";
        bool complementaryStudy=standaloneEstateStudy&&p.Study=="MONETARY_COMPLEMENTARY_SOURCES_1";
        bool signalSourceStudy=standaloneEstateStudy&&p.Study=="MONETARY_PREDICTIVE_SIGNAL_SOURCES_1";
        bool sourceFactorialStudy=standaloneEstateStudy&&p.Study=="MONETARY_PAV1_SOURCE_FACTORIAL_1";
        bool asymmetryStudy=standaloneEstateStudy&&p.Study=="MONETARY_PAV1_ASYMMETRIC_PATH_1";
        bool marginalManagementStudy=standaloneEstateStudy&&p.Study=="MONETARY_FAMILY_MARGINAL_HOLD_CLOSE_1";
        bool familyManagementStudy=standaloneEstateStudy&&p.Study=="MONETARY_LEGACY_FAMILY_MANAGEMENT_1";
        bool archiveFeedbackStudy=standaloneEstateStudy&&p.Study=="MONETARY_PAV1_ARCHIVE_FEEDBACK_1";
        bool fundedCalibrationStudy=standaloneEstateStudy&&p.Study=="MONETARY_PAV1_FUNDED_CALIBRATION_1";
        bool marginalRiskStudy=standaloneEstateStudy&&p.Study=="MONETARY_PAV1_RISK_MARGINAL_1";
        bool normalizedEstateStudy=standaloneEstateStudy&&p.Study=="MONETARY_PAV1_NORMALIZED_TRANSITION_1";
        decimal stress=decimal.Parse(stressText,System.Globalization.CultureInfo.InvariantCulture);
        bool Grid(long[]? rows)=>rows is null||rows.SequenceEqual(rows.OrderBy(x=>x).Distinct())&&
            rows.All(t=>t>=input.Start&&t<input.End+7*HistoricalDay&&t%EurStep==EurOffset);
        if(p.Study!=(captureInformationStudy?"MONETARY_CAPTURE_INFORMATION_ABLATION_1":productiveRepairStudy?"MONETARY_MULTISCALE_REPAIR_PRODUCTIVITY_1":stageInfoStudy?"MONETARY_STAGE_SPECIFIC_INFORMATION_1":attributionStudy?"MONETARY_RELATIONAL_ATTRIBUTION_1":relationalStudy?"MONETARY_RELATIONAL_COMMON_ADMISSION_1":componentStudy?"MONETARY_COMMON_FAMILY_COMPONENTS_1":dualRepairStudy?"MONETARY_EXPLICIT_HORIZON_ROBUST_REPAIR_1":familyBarrierStudy?"MONETARY_FAMILY_CONDITIONED_BARRIER_1":trajectoryGeometryStudy?"MONETARY_TRAJECTORY_GEOMETRY_1":rangeSourceStudy?"MONETARY_RANGE_SOURCE_GEOMETRY_1":complementaryStudy?"MONETARY_COMPLEMENTARY_SOURCES_1":signalSourceStudy?"MONETARY_PREDICTIVE_SIGNAL_SOURCES_1":sourceFactorialStudy?"MONETARY_PAV1_SOURCE_FACTORIAL_1":asymmetryStudy?"MONETARY_PAV1_ASYMMETRIC_PATH_1":marginalManagementStudy?"MONETARY_FAMILY_MARGINAL_HOLD_CLOSE_1":familyManagementStudy?"MONETARY_LEGACY_FAMILY_MANAGEMENT_1":archiveFeedbackStudy?"MONETARY_PAV1_ARCHIVE_FEEDBACK_1":fundedCalibrationStudy?"MONETARY_PAV1_FUNDED_CALIBRATION_1":marginalRiskStudy?"MONETARY_PAV1_RISK_MARGINAL_1":normalizedEstateStudy?"MONETARY_PAV1_NORMALIZED_TRANSITION_1":focusedEstateStudy?"MONETARY_STANDALONE_PAV1_FACTORIAL_1":standaloneEstateStudy?"MONETARY_STANDALONE_ESTATE_CONTROLS_1":monetaryReduceStudy?"MONETARY_REDUCE_COMMON_BOOK_1":"PAV1_MARKET_TIME_FX_1")||
            p.Exposure!="PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT"||
            p.SourceProtocolSha256!=input.ProtocolSha256||p.EvidenceManifestSha256!=input.EvidenceManifestSha256||
            p.Start!=input.Start||p.End!=input.End||!(p.Start<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End)||
            (standaloneEstateStudy?(fullCount!=61||originalCount!=25||valuationRegistryPath is null):(fullCount!=25||originalCount!=21))||p.OriginalInstruments.Distinct().Count()!=originalCount||
            p.OriginalInstruments.Any(n=>!input.Markets.Any(m=>m.Market.Name==n))||!input.ExtendedEconomicContext||
            !p.Stresses.SequenceEqual(new[]{0m,.5m,1m})||!p.Stresses.Contains(stress)||
            p.Variants.Length!=(captureInformationStudy?2:productiveRepairStudy?5:stageInfoStudy?6:attributionStudy?2:relationalStudy?3:componentStudy?4:dualRepairStudy?8:familyBarrierStudy?8:trajectoryGeometryStudy?6:rangeSourceStudy?3:complementaryStudy?5:signalSourceStudy?3:sourceFactorialStudy?1:asymmetryStudy?2:marginalManagementStudy?7:familyManagementStudy?6:archiveFeedbackStudy?4:(marginalRiskStudy||fundedCalibrationStudy)?2:normalizedEstateStudy?6:focusedEstateStudy?8:standaloneEstateStudy?13:monetaryReduceStudy?14:13)||
            p.Variants.Select(v=>v.Id).Distinct().Count()!=p.Variants.Length||
            input.Markets.Any(m=>!Grid(m.ScheduledClocks)||!Grid(m.AmbiguousCalendarClocks))||
            p.Variants.Any(v=>(v.UniverseCount!=originalCount&&v.UniverseCount!=fullCount)||
                (!standaloneEstateStudy&&!monetaryReduceStudy&&v.Profile.EconomicMechanism!=NativeEconomicMechanisms.Transition)||
                (monetaryReduceStudy&&(v.UniverseCount!=25||!v.Profile.UseMarketTimeFxValuation||
                    v.Profile.MinimumContractVolumeOnly||
                    v.Profile.EconomicManagement is not ("TRANSITION_VALUE" or NativeEconomicMechanisms.MonetaryReduce)))||
                !v.Profile.KeepAdmissionRiskAtFill||!v.Profile.ResizeWithinAdmissionRiskAtFill||
                v.Profile.ModelFundingAtPriorClosedSessionQuote||!v.Profile.ObserveIntentExecutionOnTicks||v.Profile.ModeledStopLatencyMs is null||
                v.Profile.LearnFromOpportunityEpisodes||v.Profile.CaptureStudyDiagnostics||v.Profile.UseStandaloneEconomicProtection!=standaloneEstateStudy))
            throw new ArgumentException("PAV1_MARKET_TIME_BINDING");
        if(monetaryReduceStudy&&(p.Variants.GroupBy(v=>v.Profile.EconomicMechanism).Count()!=7||
            p.Variants.GroupBy(v=>v.Profile.EconomicMechanism).Any(g=>g.Count()!=2||
                !g.Any(v=>v.Profile.EconomicManagement==NativeEconomicMechanisms.MonetaryReduce)||
                !g.Any(v=>v.Profile.EconomicManagement=="TRANSITION_VALUE"))))
            throw new ArgumentException("MONETARY_REDUCE_PAIRED_FAMILY_BINDING");
        if(standaloneEstateStudy&&
            (p.Variants.Count(v=>v.UniverseCount==originalCount)!=(captureInformationStudy?0:productiveRepairStudy?0:stageInfoStudy?2:componentStudy?0:dualRepairStudy?2:familyBarrierStudy||trajectoryGeometryStudy||rangeSourceStudy||complementaryStudy||signalSourceStudy?0:sourceFactorialStudy?1:asymmetryStudy?2:familyManagementStudy||marginalManagementStudy?0:archiveFeedbackStudy?2:(marginalRiskStudy||fundedCalibrationStudy)?1:normalizedEstateStudy?3:focusedEstateStudy?4:2)||
             p.Variants.Any(v=>!v.Profile.UseStandaloneEconomicProtection||!v.Profile.UseMarketTimeFxValuation||!v.Profile.ReserveObservedBarGaps||
                !v.Profile.ReserveMarginForStopRisk||!v.Profile.UseWitnessedPortfolioDrawdownGuard||
                !v.Profile.ReservePreventiveDrawdownHeadroom||!v.Profile.PersistWitnessedPortfolioCloseUntilExecutable||
                v.Profile.CompeteEconomicFamilies)||
             p.Variants.Select(v=>v.Profile.EconomicMechanism).Distinct().Count()!=(captureInformationStudy?1:productiveRepairStudy?3:stageInfoStudy?2:componentStudy?1:dualRepairStudy?3:familyBarrierStudy?4:trajectoryGeometryStudy?2:rangeSourceStudy?1:complementaryStudy||signalSourceStudy?3:familyManagementStudy||marginalManagementStudy?6:(sourceFactorialStudy||asymmetryStudy||focusedEstateStudy||normalizedEstateStudy||marginalRiskStudy||fundedCalibrationStudy||archiveFeedbackStudy)?1:7)||
             (focusedEstateStudy||normalizedEstateStudy||marginalRiskStudy||fundedCalibrationStudy||archiveFeedbackStudy)&&p.Variants.Any(v=>v.Profile.EconomicMechanism!=NativeEconomicMechanisms.Transition)||
             (normalizedEstateStudy||marginalRiskStudy||fundedCalibrationStudy||archiveFeedbackStudy)&&p.Variants.Any(v=>!v.Profile.UseRangeNormalizedPav1)||
              marginalRiskStudy&&p.Variants.Any(v=>!v.Profile.AllocatePav1AtMinimumVolume)||
              fundedCalibrationStudy&&p.Variants.Any(v=>!v.Profile.CalibrateTransitionFromFundedOutcomes)))
            throw new InvalidDataException("STANDALONE_ESTATE_PROTECTION_OR_FAMILY_BINDING");
        if(p.Variants.Any(v=>(v.Profile.UseNormalizedManagement||v.Profile.FamilyBarrierHistoryBars>0)!=stageInfoStudy))
            throw new InvalidDataException("STAGE_INFORMATION_STUDY_BINDING");
        if(stageInfoStudy)
        {
            var pav=p.Variants.Where(v=>v.Profile.UseNormalizedManagement).ToArray();
            var v33=p.Variants.Where(v=>v.Profile.FamilyBarrierHistoryBars>0).ToArray();
            if(pav.Length!=4||!pav.Select(v=>(v.UniverseCount,v.Profile.EconomicManagementTimeframe)).ToHashSet().SetEquals(
                    new (int,string?)[]{(originalCount,"H1"),(originalCount,"M15"),(fullCount,"H1"),(fullCount,"M15")})||
                pav.Any(v=>!v.Profile.RequirePav1DualHorizonAtFill||!v.Profile.UseRangeNormalizedPav1||v.Profile.FamilyBarrierHistoryBars!=0)||
                pav.Select(v=>v.Profile with {EconomicManagementTimeframe=null}).Distinct().Count()!=1||
                v33.Length!=2||v33.Any(v=>v.UniverseCount!=fullCount||v.Profile.FamilyBarrierHorizonBars!=2||
                    v.Profile.EconomicMechanism!=NativeEconomicMechanisms.Activity||v.Profile.UseNormalizedManagement)||
                !v33.Select(v=>v.Profile.FamilyBarrierHistoryBars).ToHashSet().SetEquals(new[]{144,288})||
                v33.Select(v=>v.Profile with {FamilyBarrierHistoryBars=0}).Distinct().Count()!=1)
                throw new InvalidDataException("STAGE_INFORMATION_AXES");
        }
        if(p.Variants.Any(v=>(v.Profile.ComponentProfiles is not null)!=componentStudy||v.Profile.UseRelationalCommonAdmission!=relationalStudy||(v.Profile.RelationalAllocationMode is not null)!=attributionStudy))
            throw new InvalidDataException("COMMON_COMPONENT_STUDY_BINDING");
        if(componentStudy)
        {
            string Key(PavMarketVariant v)=>string.Join("+",v.Profile.ComponentProfiles!.Select(p=>p.EconomicMechanism)
                .OrderBy(x=>x,StringComparer.Ordinal))+"|"+v.Profile.PrioritizePav1Component;
            var expected=new[]{NativeEconomicMechanisms.Range+"|False",NativeEconomicMechanisms.Activity+"|False",
                NativeEconomicMechanisms.Range+"+"+NativeEconomicMechanisms.Activity+"|False",
                NativeEconomicMechanisms.Range+"+"+NativeEconomicMechanisms.Activity+"|True"};
            if(!p.Variants.Select(Key).ToHashSet().SetEquals(attributionStudy?new[]{expected[2]}:relationalStudy?expected.Take(3):expected)||
                attributionStudy&&!p.Variants.Select(x=>x.Profile.RelationalAllocationMode).ToHashSet().SetEquals(new[]{"ORIGINAL_GREEDY","PROXY_GREEDY"})||
                p.Variants.Any(v=>v.UniverseCount!=fullCount||!v.Profile.UseRangeNormalizedPav1||!v.Profile.RequirePav1DualHorizonAtFill)||
                p.Variants.Select(v=>v.Profile with {ComponentProfiles=null,PrioritizePav1Component=false,RelationalAllocationMode=null}).Distinct().Count()!=1)
                throw new InvalidDataException("COMMON_COMPONENT_AXES");
        }
        bool Robust(string? s)=>s is "ROBUST_EQUILIBRIUM_CENTER" or "ROBUST_EQUILIBRIUM_DISPERSION" or
            "ROBUST_INTERMARKET_CENTER" or "ROBUST_INTERMARKET_DISPERSION";
        if(!stageInfoStudy&&!productiveRepairStudy&&!captureInformationStudy&&p.Variants.Any(v=>(v.Profile.RequirePav1DualHorizonAtFill||Robust(v.Profile.PredictiveSignalSource))!=(dualRepairStudy||componentStudy)))
            throw new InvalidDataException("DUAL_REPAIR_STUDY_BINDING");
        if(p.Variants.Any(v=>v.Profile.UseMultiscaleBoundaryManagement&&!productiveRepairStudy||
            (v.Profile.PredictiveSignalSource is "ROBUST_EQUILIBRIUM_REPAIR_AMPLITUDE" or "ROBUST_INTERMARKET_REPAIR_AMPLITUDE")&&!productiveRepairStudy))
            throw new InvalidDataException("PRODUCTIVE_REPAIR_STUDY_BINDING");
        if(p.Variants.Any(v=>(v.Profile.CaptureBoundaryInformation is not null)!=captureInformationStudy))
            throw new InvalidDataException("CAPTURE_INFORMATION_STUDY_BINDING");
        if(captureInformationStudy&&(!p.Variants.Select(v=>v.Profile.CaptureBoundaryInformation).ToHashSet().SetEquals(new[]{"H1","H1_M15"})||
            p.Variants.Any(v=>v.UniverseCount!=fullCount||!v.Profile.RequirePav1DualHorizonAtFill||!v.Profile.UseRangeNormalizedPav1||
                v.Profile.EconomicMechanism!=NativeEconomicMechanisms.Transition||v.Profile.EconomicManagement!="CAPTURE_VALUE"||!v.Profile.MinimumContractVolumeOnly)||
            p.Variants.Select(v=>v.Profile with {CaptureBoundaryInformation=null}).Distinct().Count()!=1))
            throw new InvalidDataException("CAPTURE_INFORMATION_AXES");
        if(productiveRepairStudy)
        {
            var management=p.Variants.Where(v=>v.Profile.UseMultiscaleBoundaryManagement).ToArray();
            var prediction=p.Variants.Where(v=>!v.Profile.UseMultiscaleBoundaryManagement).ToArray();
            if(management.Length!=3||prediction.Length!=2||p.Variants.Any(v=>v.UniverseCount!=fullCount||!v.Profile.MinimumContractVolumeOnly)||
                !management.Select(v=>v.Profile.EconomicMechanism).ToHashSet().SetEquals(new[]{NativeEconomicMechanisms.Transition,NativeEconomicMechanisms.Equilibrium,NativeEconomicMechanisms.Intermarket})||
                !prediction.Select(v=>(v.Profile.EconomicMechanism,v.Profile.PredictiveSignalSource)).ToHashSet().SetEquals(new (string?,string?)[]{
                    (NativeEconomicMechanisms.Equilibrium,"ROBUST_EQUILIBRIUM_REPAIR_AMPLITUDE"),(NativeEconomicMechanisms.Intermarket,"ROBUST_INTERMARKET_REPAIR_AMPLITUDE")}))
                throw new InvalidDataException("PRODUCTIVE_REPAIR_AXES");
        }
        if(dualRepairStudy)
        {
            var transition=p.Variants.Where(v=>v.Profile.EconomicMechanism==NativeEconomicMechanisms.Transition).ToArray();
            var repair=p.Variants.Where(v=>v.Profile.EconomicMechanism!=NativeEconomicMechanisms.Transition).ToArray();
            if(transition.Length!=4||!transition.Select(v=>(v.UniverseCount,v.Profile.UseRangeNormalizedPav1)).ToHashSet().SetEquals(
                    new[]{(originalCount,false),(originalCount,true),(fullCount,false),(fullCount,true)})||
                transition.Any(v=>!v.Profile.RequirePav1DualHorizonAtFill||v.Profile.PredictiveSignalSource is not null)||
                transition.Select(v=>v.Profile with {UseRangeNormalizedPav1=false}).Distinct().Count()!=1||
                repair.Length!=4||repair.Any(v=>v.UniverseCount!=fullCount||!v.Profile.MinimumContractVolumeOnly||v.Profile.RequirePav1DualHorizonAtFill)||
                !repair.Select(v=>(v.Profile.EconomicMechanism,v.Profile.PredictiveSignalSource)).ToHashSet().SetEquals(
                    new (string?,string?)[]{(NativeEconomicMechanisms.Equilibrium,"ROBUST_EQUILIBRIUM_CENTER"),
                        (NativeEconomicMechanisms.Equilibrium,"ROBUST_EQUILIBRIUM_DISPERSION"),
                        (NativeEconomicMechanisms.Intermarket,"ROBUST_INTERMARKET_CENTER"),
                        (NativeEconomicMechanisms.Intermarket,"ROBUST_INTERMARKET_DISPERSION")})||
                repair.GroupBy(v=>v.Profile.EconomicMechanism).Any(g=>g.Select(v=>v.Profile with {PredictiveSignalSource=null}).Distinct().Count()!=1))
                throw new InvalidDataException("DUAL_REPAIR_PROFILE_AXES");
        }
        if(!stageInfoStudy&&p.Variants.Any(v=>(v.Profile.FamilyBarrierHorizonBars>0)!=familyBarrierStudy))
            throw new InvalidDataException("FAMILY_BARRIER_STUDY_BINDING");
        if(familyBarrierStudy)
        {
            var axes=new[]{NativeEconomicMechanisms.Follow,NativeEconomicMechanisms.Reverse,NativeEconomicMechanisms.Range,NativeEconomicMechanisms.Activity}
                .SelectMany(f=>new[]{1,2}.Select(h=>((string?)f,h))).ToHashSet();
            if(!p.Variants.Select(v=>(v.Profile.EconomicMechanism,v.Profile.FamilyBarrierHorizonBars)).ToHashSet().SetEquals(axes)||
                p.Variants.Any(v=>v.UniverseCount!=fullCount||!v.Profile.MinimumContractVolumeOnly)||
                p.Variants.GroupBy(v=>v.Profile.EconomicMechanism).Any(g=>g.Select(v=>v.Profile with {FamilyBarrierHorizonBars=0}).Distinct().Count()!=1))
                throw new InvalidDataException("FAMILY_BARRIER_PAIRED_PROFILE_BINDING");
        }
        if(trajectoryGeometryStudy&&(p.Variants.Any(v=>v.UniverseCount!=fullCount||!v.Profile.MinimumContractVolumeOnly||
                !NativeTrajectoryGeometry.IsMode(v.Profile.PredictiveSignalSource))||
            !p.Variants.Select(v=>(v.Profile.EconomicMechanism,v.Profile.PredictiveSignalSource)).ToHashSet().SetEquals(
                new[]{NativeEconomicMechanisms.Range,NativeEconomicMechanisms.Activity}.SelectMany(f=>
                    new[]{NativeTrajectoryGeometry.Empirical,NativeTrajectoryGeometry.Conditional,NativeTrajectoryGeometry.Available}
                    .Select(mode=>((string?)f,(string?)mode))))))
            throw new InvalidDataException("TRAJECTORY_GEOMETRY_STUDY_BINDING");
        if(signalSourceStudy&&(!p.Variants.Select(v=>v.Profile.EconomicMechanism).ToHashSet().SetEquals(new[]{NativeEconomicMechanisms.Range,NativeEconomicMechanisms.Activity,NativeEconomicMechanisms.Intermarket})||
            p.Variants.Any(v=>v.UniverseCount!=fullCount||!v.Profile.MinimumContractVolumeOnly||v.Profile.PredictiveSignalSource is null)))throw new InvalidDataException("SIGNAL_SOURCE_STUDY_BINDING");
        if(rangeSourceStudy&&(p.Variants.Any(v=>v.UniverseCount!=fullCount||!v.Profile.MinimumContractVolumeOnly||
                v.Profile.EconomicMechanism!=NativeEconomicMechanisms.Range)||
            !p.Variants.Select(v=>v.Profile.PredictiveSignalSource).ToHashSet().SetEquals(new string?[]{
                "ORTHOGONAL_FILTER","ORTHOGONAL_AMPLITUDE_LOCAL","ORTHOGONAL_AMPLITUDE_PEERS"})))
            throw new InvalidDataException("RANGE_SOURCE_GEOMETRY_BINDING");
        if(complementaryStudy&&(p.Variants.Any(v=>v.UniverseCount!=fullCount||!v.Profile.MinimumContractVolumeOnly)||
            !p.Variants.Select(v=>(v.Profile.EconomicMechanism,v.Profile.PredictiveSignalSource)).ToHashSet().SetEquals(new (string?,string?)[]{
                (NativeEconomicMechanisms.Intermarket,"ORTHOGONAL_BASE"),(NativeEconomicMechanisms.Intermarket,"ORTHOGONAL_PEERS"),
                (NativeEconomicMechanisms.Intermarket,"ORTHOGONAL_ALL"),(NativeEconomicMechanisms.Range,"ORTHOGONAL_AMPLITUDE"),
                (NativeEconomicMechanisms.Activity,"ORTHOGONAL_AMPLITUDE")})))throw new InvalidDataException("COMPLEMENTARY_SOURCE_STUDY_BINDING");
        if(sourceFactorialStudy&&p.Variants.Any(v=>v.UniverseCount!=originalCount||v.Profile.EconomicMechanism!=NativeEconomicMechanisms.Transition||
            !v.Profile.UseRangeNormalizedPav1||v.Profile.UsePav1AsymmetricPathEntry||!v.Profile.CapturePairedTransitionEvidence||
            v.Profile.EconomicManagement!=NativeEconomicMechanisms.AsymmetricPathHold||!v.Profile.MinimumContractVolumeOnly))
            throw new InvalidDataException("PAV1_SOURCE_FACTORIAL_BINDING");
        if(asymmetryStudy&&(p.Variants.Any(v=>v.UniverseCount!=originalCount||v.Profile.EconomicMechanism!=NativeEconomicMechanisms.Transition||
            !v.Profile.UseRangeNormalizedPav1||!v.Profile.UsePav1AsymmetricPathEntry||!v.Profile.MinimumContractVolumeOnly)||
            p.Variants.Count(v=>v.Profile.EconomicManagement==NativeEconomicMechanisms.AsymmetricPathHold)!=1))throw new InvalidDataException("PAV1_ASYMMETRIC_STUDY_BINDING");
        if(marginalManagementStudy&&(!p.Variants.Select(v=>v.Profile.EconomicMechanism).ToHashSet().SetEquals(new[]{
            NativeEconomicMechanisms.Equilibrium,NativeEconomicMechanisms.Intermarket,NativeEconomicMechanisms.Follow,
            NativeEconomicMechanisms.Reverse,NativeEconomicMechanisms.Range,NativeEconomicMechanisms.Activity})||
            p.Variants.Any(v=>v.UniverseCount!=fullCount||v.Profile.EconomicManagement!=NativeEconomicMechanisms.MarginalHoldClose||!v.Profile.MinimumContractVolumeOnly)||
            p.Variants.Count(v=>v.Profile.UseActivityMonetaryGate)!=1||p.Variants.Where(v=>!v.Profile.UseActivityMonetaryGate).Select(v=>v.Profile.EconomicMechanism).Distinct().Count()!=6))
            throw new InvalidDataException("MARGINAL_FAMILY_MANAGEMENT_BINDING");
        if(familyManagementStudy&&(!p.Variants.Select(v=>v.Profile.EconomicMechanism).ToHashSet().SetEquals(new[]{
            NativeEconomicMechanisms.Equilibrium,NativeEconomicMechanisms.Intermarket,NativeEconomicMechanisms.Follow,
            NativeEconomicMechanisms.Reverse,NativeEconomicMechanisms.Range,NativeEconomicMechanisms.Activity})||
            p.Variants.Any(v=>v.UniverseCount!=fullCount||v.Profile.EconomicManagement!=NativeEconomicMechanisms.MonetaryReduce||
                !v.Profile.MinimumContractVolumeOnly)))throw new InvalidDataException("LEGACY_FAMILY_MANAGEMENT_BINDING");
        if(p.Variants.Any(v=>archiveFeedbackStudy?(v.Profile.FundedTransitionPriorDays!=12||!v.Profile.CalibrateTransitionFromFundedOutcomes||
            v.Profile.UseArchivedTransitionOutcomes!=(v.ArchivedOutcomes is not null)||
            (v.ArchivedOutcomes?.Any(x=>x.AvailableAt>=p.End||x.ClosedAt<p.SelectionFrom||
                !input.Markets.Any(m=>m.Market.Name==x.ArchiveSymbol)||v.UniverseCount==originalCount&&!p.OriginalInstruments.Contains(x.ArchiveSymbol!))??false)):
            v.ArchivedOutcomes is not null||v.Profile.FundedTransitionPriorDays!=0||v.Profile.UseArchivedTransitionOutcomes)||
            archiveFeedbackStudy&&p.Variants.GroupBy(v=>v.UniverseCount).Any(g=>g.Count(v=>v.Profile.UseArchivedTransitionOutcomes)!=1))
            throw new InvalidDataException("ARCHIVED_FEEDBACK_STUDY_BINDING");
        if(interruptions is not null)
        {
            interruptions.Validate();
            if(!componentStudy||relationalStudy||interruptions.FirstOffAt!=p.SelectionFrom+86400000L+36000000L||
                interruptions.PeriodMs!=7*86400000L||interruptions.DurationMs is not (0L or 900000L or 10800000L))
                throw new InvalidDataException("COMMON_BOOK_INTERRUPTION_PREREGISTRATION_BINDING");
        }
        string planHash=GeneralSha(planBytes),sourceHash=FactorialFileSha(sourcePath);
        Directory.CreateDirectory(directory);
        using var tape=new EerProtectionTape(protectionDirectory);
        var conditionalSource=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,
            MinimumFundingHorizonMs=standaloneEstateStudy?3_600_000L:0L,
            CaptureFamilyBarrierWindows=familyBarrierStudy||componentStudy||stageInfoStudy,
            CaptureExtendedFamilyBarrierHistory=stageInfoStudy,
            CaptureHoldingValuationGaps=standaloneEstateStudy,RecoverFreshHoldingMarks=standaloneEstateStudy,
            CaptureBetweenDecisionValuationGaps=standaloneEstateStudy,RecoverFreshRegistryHoldingMarks=standaloneEstateStudy,
            HeldRegistry=standaloneEstateStudy?LoadValuationRegistry(valuationRegistryPath):null};
        var sources=standaloneEstateStudy?new[]{conditionalSource,conditionalSource}:new[]{new EerEvidence(input),conditionalSource};
        var streamsByCount=new[]{originalCount,fullCount}.ToDictionary(count=>count,count=>input.Markets.Where(m=>count==fullCount||p.OriginalInstruments.Contains(m.Market.Name))
            .ToDictionary(m=>m.Market.Name,m=>new EerStream(m),StringComparer.Ordinal));
        var cases=p.Variants.Select(v=>
        {
            string scenario=EerHash(planHash+"|"+FormattableString.Invariant($"{stress:G29}"));
            var book=new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralProbe,
                fundingScenarioId:scenario,eurDevelopmentProfile:v.Profile);
            if(interruptions is not null)book.ConfigureResearchInterruptions(interruptions);
            if(v.ArchivedOutcomes is { } archive)book.InstallArchivedTransitionOutcomes(archive);
            return new PavMarketCase(v,book,sources[v.Profile.UseMarketTimeFxValuation?1:0],streamsByCount[v.UniverseCount],scenario);
        }).ToList();
        foreach(bool conditional in monetaryReduceStudy||standaloneEstateStudy?new[]{true}:new[]{false,true})
        {
            var profile=p.Variants.First(v=>v.Profile.UseMarketTimeFxValuation==conditional).Profile;
            var v=new PavMarketVariant(conditional?"CASH_MARKET_TIME":"CASH_STRICT",fullCount,profile);
            string scenario=EerHash(planHash+"|"+FormattableString.Invariant($"{stress:G29}"));
            cases.Add(new(v,new NativeUnifiedPortfolioEngine(NativeUnifiedPortfolioEngine.EurGeneralCash,
                fundingScenarioId:scenario,eurDevelopmentProfile:profile),sources[conditional?1:0],streamsByCount[fullCount],scenario));
        }
        var sourceContextClocks=productiveRepairStudy||stageInfoStudy||componentStudy||familyBarrierStudy||trajectoryGeometryStudy||complementaryStudy||rangeSourceStudy?input.Markets.SelectMany(m=>m.Market.H1.Select(b=>b.CloseAt))
            .Distinct().OrderBy(x=>x).ToArray():Array.Empty<long>();
        void Observe(long from,long through)
        {
            int processed=0;
            long contextState=-1;NativeSourceSeries[]? context=null;
            for(long at=from+EurOffset;at<through;at+=EurStep)
            {
                int contextIndex=productiveRepairStudy||stageInfoStudy||componentStudy||familyBarrierStudy||trajectoryGeometryStudy||complementaryStudy||rangeSourceStudy?Array.BinarySearch(sourceContextClocks,at):0;
                contextIndex=contextIndex<0?~contextIndex:contextIndex;
                long latestSourceClose=contextIndex>0?sourceContextClocks[contextIndex-1]:-1;
                if((productiveRepairStudy||stageInfoStudy||componentStudy||familyBarrierStudy||trajectoryGeometryStudy||complementaryStudy||rangeSourceStudy)&&(context is null||contextState!=latestSourceClose))
                {
                    var sourceSeries=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1));
                    context=trajectoryGeometryStudy?NativeTrajectoryGeometry.ClosedSeries(sourceSeries,at):
                        NativeComplementarySources.ClosedSeries(sourceSeries,at);contextState=latestSourceClose;
                }
                foreach(var s in sources.Distinct())s.BeginHistoricalClock();
                // Frame caches are scoped to clock/mode/universe. Scenario is
                // bound by the native call; no future point enters a frame.
                var frames=new Dictionary<(bool Mode,int Count),Ucp1Frame>();
                foreach(var c in cases)
                {
                    var key=(c.Source.MarketTimeFx,c.Variant.UniverseCount);
                    if(!frames.TryGetValue(key,out var frame))
                    {
                        var markets=c.Streams.Values.Select(s=>c.Source.Frame(s,at,c.Scenario,stress,general:true)).OfType<Ucp1MarketFrame>().ToArray();
                        frame=new(at,markets){ContextualH1Sources=context};frames.Add(key,frame);
                    }
                    tape.Between(c.Book,at-1,c.Source,c.Streams,c.Scenario,stress);
                    c.Source.Advance(c.Book,frame with {Protection=tape.GridCoverage(c.Book,at)},c.Streams,c.Scenario,stress);
                }
                if(++processed%288==0)Console.WriteLine($"{(monetaryReduceStudy?p.Study:"PAV1_MARKET_TIME")}_PROGRESS stress={stressText} clock={at} clocks={processed} books={cases.Count}");
            }
        }
        void Checkpoint(string phase)
        {
            var root=Path.Combine(directory,"checkpoints",phase);Directory.CreateDirectory(root);
            foreach(var c in cases)c.Book.WriteHistoricalEurCheckpoint(Path.Combine(root,c.Variant.Id+".json"));
            Console.WriteLine($"{(monetaryReduceStudy?p.Study:"PAV1_MARKET_TIME")}_CHECKPOINT stress={stressText} phase={phase} books={cases.Count}");
        }
        Observe(p.SelectionFrom,p.EvaluationFrom);
        var selection=cases.Select(c=>new {c.Variant.Id,Result=HistoricalBook(c.Book,new[]{p.SelectionFrom,p.EvaluationFrom}),
            Monetary=PavCashScore(c.Book,p.SelectionFrom,p.EvaluationFrom)}).ToArray();
        File.WriteAllBytes(Path.Combine(directory,"selection.json"),JsonSerializer.SerializeToUtf8Bytes(selection,Json));
        Checkpoint("SELECTION_BEFORE_LATER");
        Observe(p.EvaluationFrom,p.End);
        Checkpoint("TERMINAL");
        if(captureInformationStudy||productiveRepairStudy||stageInfoStudy||componentStudy||dualRepairStudy||familyBarrierStudy||trajectoryGeometryStudy||rangeSourceStudy||complementaryStudy||signalSourceStudy||sourceFactorialStudy||asymmetryStudy||marginalManagementStudy||familyManagementStudy||focusedEstateStudy||normalizedEstateStudy||marginalRiskStudy||fundedCalibrationStudy||archiveFeedbackStudy)File.WriteAllBytes(Path.Combine(directory,"holding-valuation-gaps.json"),
            JsonSerializer.SerializeToUtf8Bytes(conditionalSource.HoldingValuationGapReport(),Json));
        if(sourceFactorialStudy)
        {
            using var evidenceFile=File.Create(Path.Combine(directory,"paired-transition-evidence.json"));
            JsonSerializer.Serialize(evidenceFile,cases.Where(c=>c.Variant.Profile.CapturePairedTransitionEvidence).Select(c=>new {c.Variant.Id,
                Rows=c.Book.EurOpportunityReceipts.Where(x=>x.PairedTransition is not null).Select(x=>new {x.At,x.Symbol,x.Family,x.Side,x.Units,
                    x.ReservedRiskEur,x.KnownRoundTripCostEur,x.NextManagementFundingCeilingEur,x.ProtectiveStop,x.PriceTarget,x.Decision,x.PairedTransition})}),Json);
        }
        var output=new {Study=interruptions is null?p.Study:"MONETARY_EXISTING_COMMON_BOOK_INTERRUPTION_1",
            SourcePolicyStudy=p.Study,ResearchInterruptions=interruptions,Runtime=System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            PriorProcessMemoryLost=false,FullAutonomousRestartCertified=false,
            ProtectionModel="EXISTING_NATIVE_TRADE_STOP_ONLY_NO_ADVANCED_TP_OR_BREAK_EVEN_SIMULATION",
            p.Exposure,Stress=stress,ProtocolSha256=planHash,SourceSha256=sourceHash,input.EvidenceManifestSha256,
            p.Start,p.SelectionFrom,p.EvaluationFrom,p.End,Selection=selection,
            CommonBooks=cases.Select(c=>new {c.Variant.Id,c.Variant.UniverseCount,c.Variant.Profile,
                Result=HistoricalBook(c.Book,new[]{p.SelectionFrom,p.EvaluationFrom,p.End}),
                KnownClosedNetSubtotalEur=c.Book.ReconciledModelEpisodes.Sum(e=>e.Evidence.ClosedNetEur??0m),
                HeldOutMonetary=PavCashScore(c.Book,p.EvaluationFrom,p.End),
                Details=EconomicStudyDetails(c.Book,c.Source,c.Streams),
                Forecasts=HistoricalForecasts(c.Book)}).ToArray(),
            SourceAvailability=streamsByCount[fullCount].Select(x=>new {Symbol=x.Key,x.Value.Counts}).ToArray(),
            FxEvidence=sources.Distinct().Select(s=>new {Conditional=s.MarketTimeFx,Counts=s.FxEvidenceCounts,Witnesses=s.ClosedPriceWitnesses}).ToArray(),
            SharedPortfolioEvaluations=cases.Count,CheckpointPhases=2,
            FxBasis="TWO_HOURS_OPEN_SESSION_AGE_WITH_FOUR_DAY_AUTHENTIC_LATEST_PREFIX_CAP; VERIFIED_CALENDAR; MARK_ONLY_CLOSED_HOLDINGS; CONDITIONAL_NOT_BROKER_SETTLEMENT",
            SelectionBasis="FROZEN_CHRONOLOGICAL_COMMON_BOOK_DAILY_NET_LOWER_AND_TERMINAL_EQUITY; FINAL_CROSS_STRESS_SELECTION_COMBINED_FROM_SELECTION_SNAPSHOTS_ONLY",
            MarketExpansionBasis=standaloneEstateStudy?"ORIGINAL_25_VS_61_IDENTICAL_AUTHENTIC_SOURCE_AND_CLOCKS; NO_BACKFILLED_QUOTES":"FOUR_ADDITIONAL_MARKETS_ONLY_AT_AUTHENTIC_AVAILABLE_CLOCKS_NOV23_25; NO_BACKFILLED_QUOTES",
            OriginalResultsModified=false,SourceBrokerRequests=0,EconomicPromotionCertified=false,IndependentConfirmationCertified=false,Orders=0,CloudActivated=false};
        File.WriteAllBytes(Path.Combine(directory,"result.json"),JsonSerializer.SerializeToUtf8Bytes(output,Json));
        if(trajectoryGeometryStudy||complementaryStudy||rangeSourceStudy)File.WriteAllBytes(Path.Combine(directory,"clock-trace-benchmark.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            SourceSha256=sourceHash,ProtocolSha256=planHash,Quotes=ExactClockIndex<SourceQuote>.EconomicTraceBenchmark(),
            Funding=ExactClockIndex<DatedRolloverQuote>.EconomicTraceBenchmark(),Orders=0,CloudActivated=false},Json));
        Console.WriteLine($"{(monetaryReduceStudy?p.Study:"PAV1_MARKET_TIME")}_COMPLETE stress={stressText} books={cases.Count}");
        return 0;
    }
}
