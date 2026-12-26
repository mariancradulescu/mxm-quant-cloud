using System.IO.Compression;
using System.Text.Json;
using Mxm.Core;
internal static partial class Program
{
    const string NativeEconomicStudy="OWNER_NATIVE_COMPLEMENTARY_ECONOMIC_CONSUMPTION_1";
    static readonly string[] NativeEconomicArms={"COMMON_H1","FIXED_M15","ADAPTIVE_NATIVE","ADAPTIVE_CALIBRATED","PAST_DRIFT","LAST_BAR_DIRECTION"};
    record NativeEconomicSource(string Study,string SourceSha256,long From,long Until,NativeSourceSeries[] Series);
    record NativeCalibrationRow(long At,long AvailableAt,decimal Prediction,decimal Outcome);
    record NativeCalibration(decimal Alpha,decimal Drift,decimal AbsOutcome,decimal PositiveFraction,int Rows,int Days,long Latest);
    static NativeCalibration? NativeMagnitudeCalibration(IEnumerable<NativeCalibrationRow> history,long cutoff)
    {
        var known=history.Where(r=>r.At<r.AvailableAt&&r.AvailableAt<cutoff&&r.At<cutoff).ToArray();
        var days=known.GroupBy(r=>r.At/Day).ToArray();
        if(known.Length<24||days.Length<3)return null;
        decimal Average(Func<NativeCalibrationRow,decimal> f)=>days.Average(d=>d.Average(f));
        decimal second=Average(r=>r.Prediction*r.Prediction);
        decimal cross=Average(r=>r.Prediction*r.Outcome);
        // Positive-slope projection, not a universal shrinkage factor. A
        // nonpositive covariance with zero intercept gives abstention, not reversal.
        return new(second>0m?Math.Max(0m,cross/second):0m,Average(r=>r.Outcome),
            Average(r=>Math.Abs(r.Outcome)),Average(r=>r.Outcome>0m?1m:0m),known.Length,days.Length,known.Max(r=>r.AvailableAt));
    }
    static void VerifyNativeComplementaryEconomic()
    {
        var history=Enumerable.Range(1,3).SelectMany(d=>Enumerable.Range(0,8).Select(i=>
            new NativeCalibrationRow(d*Day+i*Hour,d*Day+(i+1)*Hour,i%2==0?2m:-2m,i%2==0?1m:-1m))).ToArray();
        var a=NativeMagnitudeCalibration(history,4*Day);
        Check(a is {Alpha:.5m,Rows:24,Days:3,Drift:0m},"NATIVE_ECONOMIC_PRIOR_SCALE");
        Check(NativeMagnitudeCalibration(history.Append(new(4*Day-1,4*Day,100m,-999m)),4*Day)==a,
            "NATIVE_ECONOMIC_EQUAL_CLOCK_EXCLUDED");
        Check(NativeMagnitudeCalibration(history.Select(r=>r with{Outcome=-r.Outcome}),4*Day) is {Alpha:0m},
            "NATIVE_ECONOMIC_ADVERSE_MAGNITUDE_ABSTAINS");
        Check(NativeMagnitudeCalibration(history.Take(23),4*Day) is null,"NATIVE_ECONOMIC_MISSING_SUPPORT");
        Console.WriteLine("NATIVE_COMPLEMENTARY_ECONOMIC_CALIBRATION_LITERAL_PASS");
    }
    static int EvaluateNativeComplementaryEconomic(string root,string output)
    {
        VerifyNativeComplementaryEconomic();
        string work=Path.Combine(root,"model-input");Directory.CreateDirectory(output);
        var manifest=Read<Manifest>(Path.Combine(work,"manifest.json"));
        bool annualJoint=manifest.NativeAnnualJointOpening;
        const long exposedUntil=1733011200000L;
        Check(manifest.From==1727740800000L&&manifest.Until==(annualJoint?1759276800000L:exposedUntil)&&manifest.Resume is null&&
            manifest.Policy=="DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1","NATIVE_ECONOMIC_MONETARY_SCOPE");
        if(annualJoint)Check(manifest.NativeCompleteCycleLearning&&manifest.DirectionalHeldAuthority&&
            manifest.ExecutableManagementCompetition&&manifest.AllowAlternativeFx&&manifest.ReconcileFundingCharges&&
            manifest.SegmentFrom==manifest.From,"ANNUAL_NATIVE_JOINT_COMMON_POLICY_WITH_CONTRACTUAL_FUNDING");
        if(manifest.ExecutableManagementCompetition&&!annualJoint)return EvaluateNativeExecutableManagement(root,output,manifest);
        string info=annualJoint?work:Path.Combine(root,"native-info");
        var annual=Read<NativeEconomicSource>(Path.Combine(info,"h1/source.json"));
        var m15=Read<NativeEconomicSource>(Path.Combine(info,"m15.json"));
        var moneyH1=Read<Input>(Path.Combine(work,manifest.H1)).Series;
        Check(annual.Study=="OWNER_ANNUAL_H1_ADAPTIVE_PREDICTION_1"&&m15.Study=="OWNER_ANNUAL_M15_INCREMENTAL_PREDICTION_1"&&
            annual.SourceSha256=="e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9"&&
            m15.SourceSha256=="4b326edf6997ac70e91846d4db2fd643cad2e477a0fd2faf238da02129998659"&&
            annual.From==manifest.From&&annual.Until==1759276800000L&&annual.From==m15.From&&annual.Until==m15.Until&&
            annual.Series.Length==13&&m15.Series.Length==13&&annual.Series.Sum(s=>s.Bars.Length)==78605&&
            m15.Series.Sum(s=>s.Bars.Length)==313593&&annual.Series.Select(s=>s.Symbol).Order().SequenceEqual(m15.Series.Select(s=>s.Symbol).Order()),
            "NATIVE_ECONOMIC_ANNUAL_SOURCE_BINDING");
        var panel=new NativePartialPricePanel(moneyH1);
        var arms=(annualJoint?new[]{"ADAPTIVE_NATIVE"}:NativeEconomicArms).ToDictionary(x=>x,x=>new List<Frozen>());
        var maturity=new Dictionary<(string Symbol,long At),long>();
        var census=new Dictionary<string,int>();
        NativeRealizationOrigin[] prefixReceipts=Array.Empty<NativeRealizationOrigin>();
        if(annualJoint)
        {
            string source=Path.Combine(root,"restored-native");
            var frozen=Read<Frozen[]>(Path.Combine(source,"ADAPTIVE_NATIVE-native-forecasts.json"));
            prefixReceipts=Read<NativeRealizationOrigin[]>(Path.Combine(source,"native-complementary-origin-receipts.json"));
            var issued=prefixReceipts.Where(x=>x.Forecasts.ContainsKey("ADAPTIVE_NATIVE")).ToDictionary(x=>(x.Symbol,x.At));
            Check(frozen.Length==9649&&issued.Count==9649&&frozen.Select(x=>(x.Symbol,x.At)).Distinct().Count()==9649,
                "ANNUAL_NATIVE_FROZEN_PREFIX_ROSTER");
            foreach(var f in frozen)
            {
                var x=issued[(f.Symbol,f.At)];
                Check(f.H==1&&f.Target=="Endpoint"&&f.At>=manifest.From&&f.At<exposedUntil&&f.Adaptive is not null&&
                    f.Adaptive.At==f.At&&f.Adaptive.LatestTrainingAt<f.At&&f.LatestFeedbackAt<f.At&&x.Range>0m&&
                    x.MonetaryScale>0m&&f.Adaptive.Mean==x.Forecasts["ADAPTIVE_NATIVE"]*x.Range/x.MonetaryScale&&
                    x.Outcome.HasValue==x.AvailableAt.HasValue,"ANNUAL_NATIVE_FROZEN_PREFIX_IDENTITY");
                if(x.AvailableAt is long available)
                {Check(available>x.At&&available<exposedUntil,"ANNUAL_NATIVE_PREFIX_MATURITY");maturity.Add((f.Symbol,f.At),available);}
                arms["ADAPTIVE_NATIVE"].Add(f);
            }
            Check(maturity.Count==9636&&prefixReceipts.All(x=>x.At>=manifest.From&&x.At<exposedUntil&&
                x.Outcome.HasValue==x.AvailableAt.HasValue&&(!x.AvailableAt.HasValue||
                (x.AvailableAt.Value>x.At&&x.AvailableAt.Value<exposedUntil))),"ANNUAL_NATIVE_PREFIX_RECEIPTS");
            census["ReusedFrozenPrefixForecasts"]=9649;census["CommonDecisionSupport"]=9649;
            census["CommonOutcomeUnknown"]=13;
        }
        void Count(string reason)=>census[reason]=census.GetValueOrDefault(reason)+1;
        string privateRoot=Path.Combine(work,"protected");Directory.CreateDirectory(privateRoot);
        var receipts=new List<object>();
        foreach(var h in annual.Series.OrderBy(s=>s.Symbol,StringComparer.Ordinal))
        {
            var q=m15.Series.Single(s=>s.Symbol==h.Symbol);
            var original=moneyH1.SingleOrDefault(s=>s.Symbol==h.Symbol);
            if(original is null||!manifest.Symbols.Contains(h.Symbol)){Count("NoMonetaryInstrument");continue;}
            var raw=h.Bars.ToDictionary(x=>x.CloseAt);
            Check(original.Bars.Where(x=>x.CloseAt>manifest.From&&x.CloseAt<=manifest.Until)
                .All(x=>raw.TryGetValue(x.CloseAt,out var b)&&b==x),"NATIVE_ECONOMIC_H1_OVERLAP_IDENTITY");
            var prior=annualJoint?prefixReceipts.Where(x=>x.Symbol==h.Symbol&&x.Outcome.HasValue&&x.AvailableAt.HasValue)
                .Select(x=>new NativeCalibrationRow(x.At,x.AvailableAt!.Value,x.RawAdaptive,x.Outcome!.Value))
                .OrderBy(x=>x.At).ToList():new List<NativeCalibrationRow>();
            long priorDay=-1;NativeCalibration? calibration=null;
            NativeTimeframeSourceSeries Prefix(NativeSourceSeries source,NativeBarTimeframe tf,long at)=>new(source.Symbol,tf,
                NativeClosedInformationalHistory.ReadWitnessed(at,source.Bars.Length,i=>source.Bars[i].OpenAt,i=>source.Bars[i],NativeComplementaryTimeframes.HistoryBars(tf)));
            for(int i=0;i<h.Bars.Length;i++)
            {
                var anchor=h.Bars[i];long at=anchor.CloseAt+15000L;
                if(at<(annualJoint?exposedUntil:manifest.From))continue;if(at>=manifest.Until)break;
                Count("Origins");
                if(anchor.High<=anchor.Low||panel.State(h.Symbol,anchor.CloseAt,at) is not {} state||state.Anchor!=anchor.Close)
                {Count("NoCommonMonetaryState");continue;}
                var model=NativeComplementaryTimeframes.Predict(new[]{Prefix(h,NativeBarTimeframe.H1,at),Prefix(q,NativeBarTimeframe.M15,at)},at).SingleOrDefault();
                if(model is null||model.OriginAt!=anchor.CloseAt||model.AnchorPrice!=anchor.Close||model.M15OnlyFit is not {} fixedM15)
                {Count("NoCommonModel");continue;}
                Check(model.Through<at&&model.BaselineFit.LatestAvailableAt<at&&fixedM15.LatestAvailableAt<at&&
                    model.BaselineFit.Samples==fixedM15.Samples&&fixedM15.Samples==model.Samples,"NATIVE_ECONOMIC_COMMON_CAUSAL_SUPPORT");
                long day=at/Day*Day;
                if(day!=priorDay){calibration=NativeMagnitudeCalibration(prior,day);priorDay=day;}
                decimal rawAdaptive=model.Fit.Mean,rawH1=model.BaselineFit.Mean,rawM15=fixedM15.Mean;
                decimal range=anchor.High-anchor.Low;
                var forecasts=new Dictionary<string,decimal>();
                // Freeze all alternatives BEFORE inspecting the label below.
                if(calibration is {} c)
                {
                    Check(c.Latest<day&&day<=at,"NATIVE_ECONOMIC_MATURITY");
                    forecasts["COMMON_H1"]=rawH1;forecasts["FIXED_M15"]=rawM15;
                    forecasts["ADAPTIVE_NATIVE"]=rawAdaptive;forecasts["ADAPTIVE_CALIBRATED"]=rawAdaptive*c.Alpha;
                    forecasts["PAST_DRIFT"]=c.Drift;
                    forecasts["LAST_BAR_DIRECTION"]=Math.Sign(anchor.Close-anchor.Open)*c.AbsOutcome;
                    foreach(var name in arms.Keys)
                    {
                        // Explicit normalization transfer: the monetary book
                        // uses true range, while this native estimator uses H1 span.
                        decimal mean=forecasts[name]*range/state.Scale;
                        decimal probability=name=="COMMON_H1"?model.BaselineFit.PositiveFraction:
                            name=="FIXED_M15"?fixedM15.PositiveFraction:name is "ADAPTIVE_NATIVE" or "ADAPTIVE_CALIBRATED"?
                            model.Fit.PositiveFraction:c.PositiveFraction;
                        long latest=Math.Max(model.Through,c.Latest);
                        arms[name].Add(new(h.Symbol,1,"Endpoint",at,new(at,latest,mean,probability),latest));
                    }
                    Count("CommonDecisionSupport");
                }
                else Count("NoPriorCalibration");
                // Future outcome is stored only as a matured witness for a
                // subsequent origin; decision support above never reads it.
                decimal? y=null;long? available=null;
                if(i+2<h.Bars.Length&&h.Bars[i+1].OpenAt==anchor.CloseAt&&h.Bars[i+1].CloseAt<=h.Bars[i+2].OpenAt&&
                    h.Bars[i+2].OpenAt>at&&h.Bars[i+2].OpenAt<manifest.Until)
                {
                    available=h.Bars[i+2].OpenAt;y=(h.Bars[i+1].Close-anchor.Close)/range;
                    prior.Add(new(at,available.Value,rawAdaptive,y.Value));
                    if(calibration is not null)maturity.Add((h.Symbol,at),available.Value);
                }
                if(calibration is not null&&y is null)Count("CommonOutcomeUnknown");
                receipts.Add(new{h.Symbol,At=at,Anchor=anchor.Close,Range=range,MonetaryScale=state.Scale,
                    model.SelectedMask,ModelThrough=model.Through,RawH1=rawH1,RawM15=rawM15,RawAdaptive=rawAdaptive,
                    Calibration=calibration,Forecasts=forecasts,Outcome=y,AvailableAt=available});
            }
        }
        Check(arms.Values.Select(x=>x.Count).Distinct().Count()==1&&arms.Values.First().Count>0,"NATIVE_ECONOMIC_NONEMPTY_COMMON_ROSTER");
        Write(Path.Combine(privateRoot,"native-complementary-origin-receipts.json"),receipts);
        // Store new issued predictions, not the protected frozen original input.
        foreach(var pair in arms)Write(Path.Combine(privateRoot,pair.Key+"-native-forecasts.json"),pair.Value);
        if(annualJoint)
        {
            census["NewAnnualForecasts"]=arms["ADAPTIVE_NATIVE"].Count-9649;
            Check(census["NewAnnualForecasts"]>0&&arms["ADAPTIVE_NATIVE"].Select(x=>(x.Symbol,x.At)).Distinct().Count()==arms["ADAPTIVE_NATIVE"].Count,
                "ANNUAL_NATIVE_NEW_FORECASTS");
        }
        return ConsumeNativeEconomic(work,output,manifest,arms,maturity,census,
            annualJoint?"OWNER_ANNUAL_NATIVE_JOINT_ALLOCATION_1":NativeEconomicStudy);
    }
    record NativeRealizationOrigin(string Symbol,long At,decimal Range,decimal MonetaryScale,Dictionary<string,decimal> Forecasts,decimal? Outcome,long? AvailableAt,decimal RawAdaptive=0m);
    static int EvaluateRecoveredAnnualForecasts(string root,string output,bool donorConsolidation=false,bool observerRenewal=false,bool continuousObserver=false)
    {
        string work=Path.Combine(root,"model-input"),source=Path.Combine(root,"failed-annual-forecasts");
        var manifest=Read<Manifest>(Path.Combine(work,"manifest.json"));
        const long exposedUntil=1733011200000L;
        Check(manifest.From==1727740800000L&&manifest.Until==1759276800000L&&manifest.Resume is null&&
            manifest.NativeAnnualJointOpening&&manifest.NativeCompleteCycleLearning&&manifest.DirectionalHeldAuthority&&
            manifest.ExecutableManagementCompetition&&manifest.AllowAlternativeFx&&manifest.ReconcileFundingCharges&&
            manifest.Policy=="DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1"&&manifest.SegmentFrom==manifest.From,
            "ANNUAL_RECOVERY_ORIGINAL_POLICY_BINDING");
        var frozen=Read<Frozen[]>(Path.Combine(source,"ADAPTIVE_NATIVE-native-forecasts.json"));
        var newReceipts=Read<NativeRealizationOrigin[]>(Path.Combine(source,"native-complementary-origin-receipts.json"));
        string prior=Path.Combine(root,"restored-native");
        var prefix=Read<Frozen[]>(Path.Combine(prior,"ADAPTIVE_NATIVE-native-forecasts.json"));
        var prefixReceipts=Read<NativeRealizationOrigin[]>(Path.Combine(prior,"native-complementary-origin-receipts.json"));
        Check(prefix.Length==9649&&frozen.Length>prefix.Length&&frozen.Take(prefix.Length).SequenceEqual(prefix)&&
            frozen.Select(x=>(x.Symbol,x.At)).Distinct().Count()==frozen.Length&&
            newReceipts.All(x=>x.At>=exposedUntil&&x.At<manifest.Until),
            "ANNUAL_RECOVERY_EXACT_FROZEN_PREFIX_AND_ORIGINS");
        var issued=prefixReceipts.Concat(newReceipts).Where(x=>x.Forecasts.ContainsKey("ADAPTIVE_NATIVE"))
            .ToDictionary(x=>(x.Symbol,x.At));
        Check(issued.Count==frozen.Length,"ANNUAL_RECOVERY_COMPLETE_ISSUED_ROSTER");
        var maturity=new Dictionary<(string Symbol,long At),long>();
        foreach(var f in frozen)
        {
            Check(issued.TryGetValue((f.Symbol,f.At),out var _),"ANNUAL_RECOVERY_ISSUED_IDENTITY");
            var x=issued[(f.Symbol,f.At)];
            Check(f.H==1&&f.Target=="Endpoint"&&f.At>=manifest.From&&f.At<manifest.Until&&
                f.Adaptive is not null&&f.Adaptive.At==f.At&&f.Adaptive.LatestTrainingAt<f.At&&f.LatestFeedbackAt<f.At&&
                x.Range>0m&&x.MonetaryScale>0m&&f.Adaptive.Mean==x.Forecasts["ADAPTIVE_NATIVE"]*x.Range/x.MonetaryScale&&
                x.Outcome.HasValue==x.AvailableAt.HasValue,"ANNUAL_RECOVERY_EXACT_MEAN_CAUSALITY");
            if(x.AvailableAt is long at){Check(at>x.At&&at<manifest.Until,"ANNUAL_RECOVERY_MATURITY");maturity.Add((f.Symbol,f.At),at);}
        }
        Check(maturity.Count(x=>x.Key.At<exposedUntil)==9636,"ANNUAL_RECOVERY_PREFIX_MATURITY");
        string target=Path.Combine(work,"protected");Directory.CreateDirectory(target);
        foreach(string name in new[]{"ADAPTIVE_NATIVE-native-forecasts.json","native-complementary-origin-receipts.json"})
            File.Copy(Path.Combine(source,name),Path.Combine(target,name));
        // Failed attempt had no final census; publish exact recoverable counts only.
        var census=new Dictionary<string,int>{{"ReusedFrozenPrefixForecasts",9649},{"NewAnnualForecasts",frozen.Length-9649},
            {"CommonDecisionSupport",frozen.Length},{"CommonOutcomeUnknown",frozen.Length-maturity.Count}};
        if(manifest.AnnualContinuitySelection)
        {
            Check(frozen.Length==63106&&maturity.Count==63084,"ANNUAL_CONTINUITY_CONSERVED_COMPLETE_FORECAST_ROSTER");
            if(observerRenewal)
            {
                var h2=Read<Frozen[]>(Path.Combine(work,"observation-h2-forecasts.json"));
                var extra=Read<ObservationHorizonMaturity[]>(Path.Combine(work,"observation-h2-maturities.json"))
                    .ToDictionary(x=>(x.Symbol,x.H,x.At),x=>x.AvailableAt);
                var seed=Read<NativeCompleteCycleOutcome[]>(Path.Combine(work,"observer-seed.json"));
                Check(h2.Length>0&&h2.All(f=>f.H==2&&f.Target=="Endpoint"&&f.At>=manifest.From&&f.At<manifest.Until&&
                    manifest.Symbols.Contains(f.Symbol)&&f.Adaptive is not null&&f.Adaptive.At==f.At&&f.Adaptive.LatestTrainingAt<f.At&&f.LatestFeedbackAt<f.At)&&
                    h2.Select(f=>(f.Symbol,f.H,f.At)).Distinct().Count()==h2.Length,"ANNUAL_H2_ORIGINAL_ISSUE");
                var h2Keys=h2.Select(f=>(f.Symbol,f.H,f.At)).ToHashSet();
                Check(extra.Count>0&&extra.All(x=>h2Keys.Contains(x.Key)&&x.Value>x.Key.At&&x.Value<manifest.Until),
                    "ANNUAL_H2_SEPARATE_MATURITY");
                Check(seed.Length==77&&seed.Select(x=>x.Id).Distinct().Count()==77&&
                    seed.All(x=>x.MonetaryComplete&&!x.CurrentPolicy&&x.PolicySource==IndependentObservationPolicy&&
                        x.BookDomain==NativeResearchMonetaryScenario.Domain&&x.OriginAt>=manifest.From&&
                        x.OriginAt<=x.OpenedAt&&x.OpenedAt<x.ClosedAt&&x.ClosedAt<=x.AvailableAt&&x.AvailableAt<manifest.Until),
                    "ANNUAL_OBSERVER_CAUSAL_SEED_IDENTITY");
                var original=frozen.Select(f=>f with{SelectionSource="ADAPTIVE_NATIVE"}).Concat(h2).ToArray();
                var donor=TransferDonorForecasts(work,manifest,original,maturity,extra,manifest.From,output);
                Check(donor.Length==original.Length&&donor.Select(x=>(x.Symbol,x.H,x.At,x.Target)).SequenceEqual(original.Select(x=>(x.Symbol,x.H,x.At,x.Target)))&&
                    donor.All(x=>x.Adaptive!.LatestTrainingAt<x.At&&x.LatestFeedbackAt<x.At),"ANNUAL_H2_DONOR_CAUSAL_IDENTITY");
                Write(Path.Combine(target,"annual-h2-observer-issued-forecasts.json"),donor);
                Write(Path.Combine(output,"observer-renewal-preparation.json"),new{H1=frozen.Length,H2=h2.Length,H2Maturities=extra.Count,
                    ObserverRows=seed.Length,FirstObserverAvailableAt=seed.Min(x=>x.AvailableAt),LastObserverAvailableAt=seed.Max(x=>x.AvailableAt),
                    ObserverAvailableBeforeFirstDecision=seed.Count(x=>x.AvailableAt<manifest.From),CausalPerDecisionRelease=true,
                    PriorPolicyReplayed=false,OriginalPredictorRefitted=false});
                census["H2Issued"]=h2.Length;census["H2Maturities"]=extra.Count;
                return ConsumeNativeEconomic(work,output,manifest,new Dictionary<string,List<Frozen>>{
                    {"ANNUAL_H2_OBSERVER_RENEWAL",donor.ToList()}},maturity,census,continuousObserver?ContinuousObserverStudy:"OWNER_ANNUAL_H2_OBSERVER_RENEWAL_1",original,extra,seed,continuousObserver);
            }
            if(donorConsolidation)
            {
                var timer=System.Diagnostics.Stopwatch.StartNew();
                var original=frozen.Select(f=>f with{SelectionSource="ADAPTIVE_NATIVE"}).ToArray();
                var donor=TransferDonorForecasts(work,manifest,original,maturity,null,manifest.From,output,jointDiagnostic:true);
                Check(donor.Length==frozen.Length&&donor.Select(x=>(x.Symbol,x.H,x.At,x.Target)).SequenceEqual(original.Select(x=>(x.Symbol,x.H,x.At,x.Target)))&&
                    donor.All(x=>x.Adaptive!.LatestTrainingAt<x.At&&x.LatestFeedbackAt<x.At),"ANNUAL_DONOR_IDENTITY_CAUSALITY");
                Write(Path.Combine(output,"annual-donor-preparation.json"),new{OriginalForecasts=original.Length,Changed=donor.Count(x=>x.SelectionSource=="CAUSAL_DONOR_RESIDUAL_TRANSFER_V2"),
                    ForecastHorizons=new[]{1},ReferenceCycles=541,AdditionalObserverSeed=0,ElapsedMilliseconds=timer.ElapsedMilliseconds,
                    IndependentGeneralization=false,OriginalPredictorRefitted=false});
                Write(Path.Combine(target,"annual-donor-issued-forecasts.json"),donor);
                return ConsumeNativeEconomic(work,output,manifest,new Dictionary<string,List<Frozen>>{
                    {"ANNUAL_DONOR_CONSOLIDATED",donor.ToList()},
                    {"ANNUAL_PATH_SEARCH",original.ToList()},
                    {"ANNUAL_PATH_CALIBRATED",original.ToList()}},
                    maturity,census,"OWNER_ANNUAL_DONOR_CONSOLIDATION_1",original);
            }
            AddAnnualInformationalPeers(work,output,manifest,issued);
            var selected=SelectAnnualForecasts(frozen,issued,target,output);
            return ConsumeNativeEconomic(work,output,manifest,new Dictionary<string,List<Frozen>>{{"ADAPTIVE_NATIVE",selected.ToList()}},
                maturity,census,CausalContinuityStudy);
        }
        return ConsumeNativeEconomic(work,output,manifest,new Dictionary<string,List<Frozen>>{{"ADAPTIVE_NATIVE",frozen.ToList()}},
            maturity,census,"OWNER_ANNUAL_NATIVE_JOINT_ALLOCATION_1");
    }
    static void VerifyAnnualObserverReleaseCausality()
    {
        const long day=86400000;
        var row=new NativeCompleteCycleOutcome("observer","X",1,2,day,day+1,day+2,day+3,
            1m,2m,1m,0m,0m,0m,0m,0m,1m,NativeResearchMonetaryScenario.Domain,IndependentObservationPolicy,new string('a',64),true,false);
        NativeCompleteCycleSample[] Sample(int h,long at)=>NativeCausalMonetaryCalibration.SelectCompleteCycles(new[]{row},"X",1,h,at,at,
            NativeResearchMonetaryScenario.Domain,1,1);
        Check(Sample(2,day+3).Length==0&&Sample(2,day+4).Length==1&&Sample(1,day+4).Length==0,
            "ANNUAL_OBSERVER_STRICT_RELEASE_AND_HORIZON");
    }
    const string ExecutableManagementStudy="OWNER_NATIVE_EXECUTABLE_MANAGEMENT_COMPARISON_1";
    const string DirectionalAuthorityStudy="OWNER_NATIVE_DIRECTIONAL_HELD_AUTHORITY_1";
    const string NativeCycleStudy="OWNER_NATIVE_COMPLETE_CYCLE_CONSUMPTION_1";
    static int EvaluateNativeExecutableManagement(string root,string output,Manifest manifest)
    {
        string work=Path.Combine(root,"model-input"),source=Path.Combine(root,"restored-native");
        var frozen=Read<Frozen[]>(Path.Combine(source,"ADAPTIVE_NATIVE-native-forecasts.json"));
        var receipts=Read<NativeRealizationOrigin[]>(Path.Combine(source,"native-complementary-origin-receipts.json"));
        var issued=receipts.Where(x=>x.Forecasts.ContainsKey("ADAPTIVE_NATIVE")).ToDictionary(x=>(x.Symbol,x.At));
        Check(manifest.AllowAlternativeFx&&manifest.ContextMode=="UNCONDITIONAL"&&frozen.Length==9649&&issued.Count==9649&&
            frozen.Select(x=>(x.Symbol,x.At)).Distinct().Count()==frozen.Length,"EXECUTABLE_MANAGEMENT_ORIGINAL_FORECAST_ROSTER");
        var maturity=new Dictionary<(string Symbol,long At),long>();
        foreach(var f in frozen)
        {
            Check(issued.TryGetValue((f.Symbol,f.At),out var _),"EXECUTABLE_MANAGEMENT_ORIGIN_IDENTITY");
            var x=issued[(f.Symbol,f.At)];
            Check(f.H==1&&f.Target=="Endpoint"&&f.At>=manifest.From&&f.At<manifest.Until&&
                f.Adaptive is not null&&f.Adaptive.At==f.At&&f.Adaptive.LatestTrainingAt<f.At&&f.LatestFeedbackAt<f.At&&
                x.Range>0m&&x.MonetaryScale>0m&&f.Adaptive.Mean==x.Forecasts["ADAPTIVE_NATIVE"]*x.Range/x.MonetaryScale,
                "EXECUTABLE_MANAGEMENT_ORIGINAL_MEAN_AND_CLOCK");
            Check(x.Outcome.HasValue==x.AvailableAt.HasValue,"EXECUTABLE_MANAGEMENT_MATURITY_PAIR");
            if(x.AvailableAt is long at){Check(at>x.At&&at<manifest.Until,"EXECUTABLE_MANAGEMENT_MATURITY_CLOCK");maturity.Add((f.Symbol,f.At),at);}
        }
        Check(maturity.Count==9636,"EXECUTABLE_MANAGEMENT_ORIGINAL_MATURITY_ROSTER");
        // The new successor uses the already conserved 980-clock diagnosis.
        // Do not scan the same historical targets again.
        if(!manifest.DirectionalHeldAuthority)DiagnoseExposedAuthority(work,Path.Combine(output,"authority"),true);
        return ConsumeNativeEconomic(work,output,manifest,new Dictionary<string,List<Frozen>>{{"ADAPTIVE_NATIVE",frozen.ToList()}},maturity,
            new Dictionary<string,int>{{"CommonDecisionSupport",frozen.Length},{"CommonOutcomeUnknown",frozen.Length-maturity.Count}},
            manifest.NativeCompleteCycleLearning?NativeCycleStudy:
                manifest.DirectionalHeldAuthority?DirectionalAuthorityStudy:ExecutableManagementStudy);
    }
    static int ConsumeNativeEconomic(string work,string output,Manifest manifest,Dictionary<string,List<Frozen>> arms,
        Dictionary<(string Symbol,long At),long> maturity,Dictionary<string,int> census,string study,Frozen[]? originalDonorContext=null,
        Dictionary<(string Symbol,int H,long At),long>? extraMaturities=null,NativeCompleteCycleOutcome[]? observerSeed=null,bool continuousObserver=false)
    {
        string privateRoot=Path.Combine(work,"protected");Directory.CreateDirectory(privateRoot);
        var names=arms.Keys.ToArray();
        var envs=names.Select(n=>new EnvironmentData(work,arms[n].ToArray(),maturity,extraMaturities)).ToArray();
        if(observerSeed is not null)
            foreach(var e in envs)
            {
                Check(!e.ReferenceCycles.Select(x=>x.Id).Intersect(observerSeed.Select(x=>x.Id)).Any(),"ANNUAL_OBSERVER_REFERENCE_DISJOINT");
                // The selector enforces OriginAt < offer origin and AvailableAt < decision time for every use.
                e.IndependentCycles.AddRange(observerSeed);
            }
        Check(envs.All(e=>e.RobustPolicy&&e.NativeComplementaryEconomicStudy&&e.M.AllowAlternativeFx),"NATIVE_ECONOMIC_COMMON_ENGINE");
        if(originalDonorContext is not null)
        {
            var context=originalDonorContext.ToDictionary(x=>(x.Symbol,x.H,x.At,x.Target));
            foreach(var e in envs){e.OriginalContextForecasts=context;e.AnnualConsolidation=true;}
            EnvironmentData? sharedPath=null;
            for(int i=0;i<names.Length;i++)
                if(names[i] is "ANNUAL_PATH_SEARCH" or "ANNUAL_PATH_CALIBRATED")
                {
                    envs[i].EnableJointPath(work,names[i]=="ANNUAL_PATH_SEARCH"?2:3,sharedPath);
                    sharedPath??=envs[i];
                }
        }
        var books=names.Select((n,i)=>new Book(n,envs[i],work,output,jointResourceFrontier:originalDonorContext is not null)).ToArray();
        Check(!continuousObserver||names.Length==1&&observerSeed is not null&&originalDonorContext is not null&&
            manifest.NativeAnnualJointOpening&&manifest.AnnualContinuitySelection,"CONTINUOUS_OBSERVER_SCOPE");
        using var observer=continuousObserver?new ContinuousObserver(work,output,
            new EnvironmentData(work,arms[names[0]].ToArray(),maturity,extraMaturities),envs[0],books[0],observerSeed!,originalDonorContext!):null;
        var replayTimer=System.Diagnostics.Stopwatch.StartNew();
        var decisionGrid=manifest.NativeAnnualJointOpening?Enumerable.Range(0,(int)((manifest.Until-manifest.From)/Hour))
            .Select(i=>manifest.From+i*Hour+15000L):Enumerable.Empty<long>();
        var clockSet=Enumerable.Range(0,(int)((manifest.Until-manifest.From)/60000)).Select(i=>manifest.From+i*60000L)
            .Concat(arms.Values.First().Select(x=>x.At)).Concat(decisionGrid).ToHashSet();
        if(manifest.NativeAnnualJointOpening)
            foreach(var c in envs[0].TermsBy.Values.Select(x=>x.Terms.Contract))
            {
                long cursor=manifest.From-1;
                while(NativeBrokerContractCosts.NextScheduledSwapCharge(c,cursor) is long chargeClock&&chargeClock<manifest.Until)
                {Check(chargeClock>cursor,"ANNUAL_FUNDING_EXACT_SCHEDULER_PROGRESS");clockSet.Add(chargeClock);cursor=chargeClock;}
            }
        var clocks=clockSet.OrderBy(x=>x).ToArray();
        long groups=0,rawRecords=0;int clock=0;bool complete=false;
        void Clock(long at)
        {
            observer?.BeforeClock(at);
            foreach(var book in books)book.Clock(at);
            observer?.AfterClock(at);
            var date=DateTimeOffset.FromUnixTimeMilliseconds(at);
            if(at>manifest.From&&date.Day==1&&at%Day==0)
            {foreach(var env in envs)env.VerifyFundingFixingRestore();foreach(var book in books)book.MonthlyRestore(at);}
        }
        using var rawTicks=File.OpenRead(Path.Combine(work,manifest.Ticks));
        using Stream tickStream=manifest.Ticks.EndsWith(".gz",StringComparison.Ordinal)?new GZipStream(rawTicks,CompressionMode.Decompress,true):rawTicks;
        using var reader=new BinaryReader(tickStream);Tick? next=Next(reader);
        try
        {
            while(next is not null)
            {
                long at=next.At;
                Check(at>=manifest.From&&at<manifest.Until,"NATIVE_ECONOMIC_TICK_SCOPE");
                while(clock<clocks.Length&&clocks[clock]<at){Clock(clocks[clock]);clock++;}
                do{foreach(var env in envs)env.Update(next);observer?.Update(next);rawRecords++;next=Next(reader);}while(next is not null&&next.At==at);
                if(clock<clocks.Length&&clocks[clock]==at){Clock(at);clock++;}
                foreach(var book in books)book.Tick(at);
                observer?.Tick(at);
                groups++;
            }
            while(clock<clocks.Length){Clock(clocks[clock]);clock++;}
            if(manifest.NativeAnnualJointOpening)Check(rawRecords==524180558L,"ANNUAL_NATIVE_ACTUAL_CONSUMED_TICK_COUNT");
            foreach(var book in books)book.FinalizeNative(manifest.Until-1);
            var results=books.Select(book=>book.Finish(manifest.Until-1)).ToArray();
            var money=books.Select(book=>book.NativeComplementaryMoneySummary()).ToArray();
            observer?.Save(true);
            Write(Path.Combine(output,"summary.json"),new{Study=study,manifest.From,manifest.Until,
                OriginalSourceAnnualBars=new{H1=78605,M15=313593,Symbols=13},Coverage=census,CommonForecasts=arms.Values.First().Count,
                Books=results,Money=money,RawTimestampGroups=groups,RawTickRecords=rawRecords,
                NativeAnnualJointOpening=manifest.NativeAnnualJointOpening,ZeroWaitReferenceEur=300m,ZeroWaitExecutedAsBook=false,
                InitialCapitalEurPerAlternative=300,CapitalResets=0,OriginalForecastsRefitted=0,OriginalPoliciesReplayed=0,
                SourceBrokerRequests=0,Orders=0,CloudActivated=false,IndependentConfirmation=false,AnnualQualification=false,
                HistoricalBrokerAuthorityCertified=false,ContinuousDrawdownCertified=false,ExposedDevelopment=true,
                SuccessorClockHistoricalProxy=true,HistoricalSlippageCalibrated=false,FinalProductEngineMigrated=false,
                ReplayElapsedMilliseconds=replayTimer.ElapsedMilliseconds});
            complete=true;return 0;
        }
        finally
        {
            if(!complete)observer?.Save(false);
            foreach(var book in books)book.PreservePartial(complete);
            for(int i=0;i<envs.Length;i++)envs[i].SaveFundingFixings(privateRoot,names[i]);
        }
    }
}
