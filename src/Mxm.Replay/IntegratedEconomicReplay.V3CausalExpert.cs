using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string V3CausalExpertStudy="OWNER_V3_CAUSAL_EXPERT_ACTIVE_PROTECTION_1";
    const string V3CoherentStudy="OWNER_V3_COHERENT_RESIDUAL_EXPERT_1";
    const string V3JointStudy="OWNER_V3_JOINT_ALTERNATIVE_FRONTIER_1";
    const string V3RegimeStudy="OWNER_V3_SELECTED_ACTION_REGIME_VETO_1";
    const string V3PairedRegimeStudy="OWNER_V3_PAIRED_REGIME_MEMORY_1";
    const string V3FrontierRegimeStudy="OWNER_V3_FRONTIER_REGIME_FEEDBACK_1";
    const string V3StopReserveStudy="OWNER_V3_CAUSAL_STOP_RESERVE_1";
    sealed record V3Manifest(SSource[] Sources,string FrozenDirectory,string Study,bool RecoverHeldCoveredValuations=false,bool RecoverClosedCoveredValuations=false,
        Dictionary<string,int[]>? RecoveryAffectedBooks=null,
        string? RecoveryRegistry=null,string? RecoveryRegistrySha256=null,int? JointSearchWidth=null,
        string? StopWitnessDirectory=null,Dictionary<string,string>? StopWitnessIndexSha256=null);
    sealed record V3Adjusted(XScored Original,NativeFrozenActionAdjustment? Adjustment,bool AdjustmentAuthorized,decimal Gross,decimal Lower)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public NativeFrozenConditionalDistribution? Coherent {get;init;}
    }
    public static int V3CausalExpertProof()
    {
        long day=InfoDay;
        var rows=Enumerable.Range(0,30).Select(i=>new NativeFrozenActionFeedback("R"+i,"K","P",day*(1+i/5)+i,
            day*(1+i/5)+i+1,1m,0m,2m,1m)).ToArray();
        var fit=NativeFrozenActionCalibration.Fit(rows.Append(new("F","K","P",9*day,10*day,0m,0m,100m,100m)),
            "K","P",10*day,1m,0m,.1m);
        if(fit is null||fit.Rows!=30||fit.LatestAvailableAt>=10*day||fit.Gross<=1m||fit.Net<=0m||
            NativeFrozenActionCalibration.Fit(rows,"other","P",10*day,1m,0m,.1m) is not null)
            throw new InvalidDataException("V3_CAUSAL_CALIBRATION_LITERAL");
        var trials=rows.Select(x=>new NativeFrozenActionCalibrationTrial(x.Identity,x.TargetKey,x.Expert,x.DecisionAt,x.AvailableAt,
            x.ActualGross,x.ActualNet,false,true));
        if(!NativeFrozenActionCalibration.UseAdjustment(trials,"K","P",10*day)||
            NativeFrozenActionCalibration.UseAdjustment(trials.Select(x=>x with{ActualGross=-1m}),"K","P",10*day))
            throw new InvalidDataException("V3_BRUT_AND_NET_UTILITY_GUARD");
        var varied=rows.Select((x,i)=>x with{ActualGross=x.ActualGross+(i%7)-3m,
            ActualNet=x.ActualNet+(i%5)-2m}).ToArray();
        var coherent=NativeFrozenActionCalibration.FitCoherent(varied.Append(new("F","K","P",9*day,10*day,0m,0m,100m,100m)),
            "K","P",10*day,1m,0m,.1m,4m);
        if(coherent is null||coherent.Rows!=30||coherent.LatestAvailableAt>=10*day||
            coherent.Scenarios.Any(x=>x.Gross-x.Debit!=x.Net||x.Identity=="F")||
            coherent.Gross-coherent.Debit!=coherent.Net||coherent.ConservativeLossProxy<4m||
            coherent.Uncertainty<.1m||coherent.EffectiveDaysProxy>coherent.Days||coherent.ContinuousRiskCertified||
            coherent.Q10>coherent.Q50||coherent.Q50>coherent.Q90)
            throw new InvalidDataException("V3_COHERENT_MONEY_AND_CAUSALITY");
        var reversed=NativeFrozenActionCalibration.FitCoherent(varied.Reverse(),"K","P",10*day,1m,0m,.1m,4m);
        if(reversed is null||reversed.EvidenceIdentity!=coherent.EvidenceIdentity)
            throw new InvalidDataException("V3_COHERENT_PREFIX_ORDER");
        // Synthetic alternating day-level adverse outcomes: a test of the
        // existing dependence guard, not a threshold relaxation. Keep a
        // separate strongly dependent prefix to prove that no veto is inferred.
        var adverse=Enumerable.Range(0,40).Select(i=>new NativeSelectedActionFeedback("V"+i,1,"1/1",
            day*(1+i/2)+i*10,day*(1+i/2)+i*10+1,-2m-(i/2%2)*.1m,-3m-(i/2%2)*.2m)).ToArray();
        long decision=22*day;
        var veto=NativeSelectedActionRegime.Assess(adverse,1,"1/1",decision);
        if(!veto.Veto||veto.Rows!=40||veto.LatestAvailableAt>=decision||
            NativeSelectedActionRegime.Assess(adverse.Append(new("FUTURE",1,"1/1",decision-1,decision,999m,999m)),1,"1/1",decision)!=veto||
            NativeSelectedActionRegime.Assess(adverse.Reverse(),1,"1/1",decision)!=veto||
            NativeSelectedActionRegime.Assess(adverse,-1,"1/1",decision).Veto||
            NativeSelectedActionRegime.Assess(adverse,1,null,decision).Veto||
            NativeSelectedActionRegime.Assess(adverse.Select(x=>x with{Gross=-2m,Net=-3m}),1,"1/1",decision).Veto)
            throw new InvalidDataException("V3_CAUSAL_SELECTED_REGIME_VETO");
        var ps=new NativePairedRegimeState(1,1,1,1,1,null);
        var pl=Enumerable.Range(0,40).SelectMany(i=>{
            long at=day*(1+i/2)+i*10;
            return new[]{new NativePairedRegimeLabel("B"+i,"earlier","B","BG"+i,at,at+1,ps,1m,0m),
                new NativePairedRegimeLabel("A"+i,"earlier","A","AG"+i,at,at+2,ps,3m+(i/2%2)*.1m,2m+(i/2%2)*.2m)};
        }).ToArray();
        var pv=NativePairedRegimeMemory.Compare(pl,"B","A",ps,22*day,"later");
        if(!pv.Switch||pv.TransferredPairs!=pv.Pairs||pv.LookbackDays==7||
            NativePairedRegimeMemory.Compare(pl,"A","B",ps,22*day,"later").Switch||
            NativePairedRegimeMemory.Compare(pl.Reverse(),"B","A",ps,22*day,"later")!=pv||
            NativePairedRegimeMemory.Compare(pl.Append(pl[0] with{Origin=22*day-1,AvailableAt=22*day}),"B","A",ps,22*day,"later")!=pv)
            throw new InvalidDataException("V3_CAUSAL_PAIRED_REGIME_MEMORY");
        var fs=new decimal?[]{1m,1m,1m,1m,1m,null,null,null,null};
        var fl=Enumerable.Range(0,40).Select(i=>{
            long at=day*(1+i/2)+i*10;
            return new NativeFrontierRegimeLabel("F"+i,"policy","geometry"+i,"earlier",at,at+1,1m,2m,fs,4m,3m,
                1m+(i/2%2)*.1m,(i/2%2)*.2m);
        }).ToArray();
        var fv=NativeFrontierRegimeFeedback.Assess(fl,"policy",1m,2m,fs,22*day,"later");
        if(fv.Delta>=0m||fv.TransferredRows!=40||fv.LatestAvailableAt>=22*day||
            NativeFrontierRegimeFeedback.Assess(fl.Reverse(),"policy",1m,2m,fs,22*day,"later")!=fv||
            NativeFrontierRegimeFeedback.Assess(fl,"other",1m,2m,fs,22*day,"later").Delta!=0m||
            NativeFrontierRegimeFeedback.Assess(fl,"policy",4m,2m,fs,22*day,"later").Delta!=0m||
            NativeFrontierRegimeFeedback.Assess(fl.Append(fl[0] with{Origin=22*day-1,AvailableAt=22*day}),"policy",1m,2m,fs,22*day,"later")!=fv)
            throw new InvalidDataException("V3_CAUSAL_FRONTIER_REGIME_FEEDBACK");
        return JointNetProof();
    }
    static NativeReusableValuationRegistry? V3RecoveryRegistry(V3Manifest m)
    {
        if(m.RecoveryRegistry is null&&m.RecoveryRegistrySha256 is null)return null;
        if(!m.RecoverClosedCoveredValuations||m.RecoveryRegistry is null||
            m.RecoveryRegistrySha256 is null||FactorialFileSha(m.RecoveryRegistry)!=m.RecoveryRegistrySha256)
            throw new InvalidDataException("V3_RECOVERY_REGISTRY_BINDING");
        return LoadValuationRegistry(m.RecoveryRegistry);
    }
    public static int RunV3CausalExpert(string manifestPath,string output)
    {
        var m=JsonSerializer.Deserialize<V3Manifest>(File.ReadAllBytes(manifestPath),Json)!;
        bool regime=m.Study==V3RegimeStudy;
        bool paired=m.Study==V3PairedRegimeStudy;
        bool frontier=m.Study==V3FrontierRegimeStudy;
        bool stopRisk=m.Study==V3StopReserveStudy;
        bool joint=m.Study==V3JointStudy||regime||paired||frontier||stopRisk;
        if(stopRisk!=(m.StopWitnessDirectory is not null&&m.StopWitnessIndexSha256 is not null))throw new InvalidDataException("V3_STOP_RESERVE_SCOPE");
        bool coherent=m.Study==V3CoherentStudy||joint;
        if(joint!=(m.JointSearchWidth is >0)||joint&&(!m.RecoverClosedCoveredValuations||m.RecoveryAffectedBooks is not null))
            throw new InvalidDataException("V3_JOINT_EXPLICIT_SCOPE");
        if((!coherent&&m.Study!=V3CausalExpertStudy)||m.Sources.Length!=2||m.RecoverHeldCoveredValuations&&!coherent||m.RecoverClosedCoveredValuations&&!m.RecoverHeldCoveredValuations)throw new InvalidDataException("V3_FROZEN_SCOPE");
        if(m.RecoveryAffectedBooks is not null&&(!m.RecoverClosedCoveredValuations||
            m.RecoveryAffectedBooks.Count==0||m.RecoveryAffectedBooks.Any(x=>!m.Sources.Any(s=>s.Label==x.Key)||
                x.Value.Length==0||x.Value.Distinct().Count()!=x.Value.Length||x.Value.Any(c=>c is not (0 or 2)))))
            throw new InvalidDataException("V3_AFFECTED_BOOK_SCOPE");
        var registry=V3RecoveryRegistry(m);
        Directory.CreateDirectory(output);var results=new List<object>();
        using var frozen=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(m.FrozenDirectory,"summary.json")));
        if(frozen.RootElement.GetProperty("Study").GetString()!=CompatibleActionStudy)throw new InvalidDataException("V3_REFERENCE_STUDY");
        var sharedPairHistory=new Dictionary<(string Symbol,int H),List<NativePairedRegimeLabel>>();
        var frontierHistory=new Dictionary<(string Symbol,int H),List<NativeFrontierRegimeLabel>>();
        var orderedSources=paired||frontier?m.Sources.OrderBy(x=>JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(x.Plan),Json)!.SelectionFrom).ThenBy(x=>x.SourceSha256,StringComparer.Ordinal).ToArray():m.Sources;
        foreach(var spec in orderedSources)
        {
            if(m.RecoveryAffectedBooks is not null&&!m.RecoveryAffectedBooks.ContainsKey(spec.Label))continue;
            var original=frozen.RootElement.GetProperty("Sources").EnumerateArray().Single(x=>x.GetProperty("Source").GetString()==spec.Label);
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256||original.GetProperty("SourceSha256").GetString()!=spec.SourceSha256)
                throw new InvalidDataException("V3_FROZEN_SOURCE");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(spec.Plan),Json)!;
            if(plan.Start!=input.Start||plan.End!=input.End||plan.EvidenceManifestSha256!=input.EvidenceManifestSha256||
                plan.SourceProtocolSha256!=input.ProtocolSha256)throw new InvalidDataException("V3_FROZEN_PROTOCOL");
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
            var recovery=m.RecoverHeldCoveredValuations?new EerEvidence(input){ValuationTape=tape,RecoverClosedCoveredHeldMarks=m.RecoverClosedCoveredValuations,
                HeldRegistry=registry,RecoveryRegistryIdentity=m.RecoveryRegistrySha256}:null;
            var panel=new NativePartialPricePanel(input.Markets.Select(x=>new NativeSourceSeries(x.Market.Name,x.Market.OfficialAssetClass,x.Market.H1)));
            var clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(x=>x).ToArray();
            string frozenDir=Path.Combine(m.FrozenDirectory,spec.Label),local=Path.Combine(output,spec.Label);
            Directory.CreateDirectory(local);
            var scores=XFrozenRows(frozenDir,"forecasts").Select(x=>x.Deserialize<XScored>(Json)??throw new InvalidDataException("V3_SCORE")).ToArray();
            var unique=scores.Select(x=>(x.Model,x.Symbol,x.H,x.At)).Distinct().Count();
            if(unique!=scores.Length||scores.Any(x=>x.Source!=spec.Label||x.Forecast.DecisionAt!=x.At||
                x.Forecast.LatestAvailableAt>=x.At||x.H is not (1 or 2)||x.Side is not (-1 or 1)||
                x.ActualNet.HasValue&&(!x.ActualGross.HasValue||x.ActualAvailableAt is not long av||av<=x.At)))
                throw new InvalidDataException("V3_FROZEN_SCORE_IDENTITY");
            string Id(XScored x)=>NativeActionTargets.Hash(new{x.Source,x.Model,x.Symbol,x.H,x.At,x.Role,x.Side});
            var adjusted=new List<V3Adjusted>();
            foreach(var group in scores.GroupBy(x=>(x.Model,x.Forecast.TargetKey)))
            {
                var history=group.Where(x=>x.ActualGross.HasValue&&x.ActualNet.HasValue&&x.ActualAvailableAt.HasValue)
                    .Select(x=>new NativeFrozenActionFeedback(Id(x),x.Forecast.TargetKey,x.Model,x.At,x.ActualAvailableAt!.Value,
                        x.Forecast.Gross,x.Forecast.Net,x.ActualGross!.Value,x.ActualNet!.Value)).ToArray();
                var trials=new List<NativeFrozenActionCalibrationTrial>();
                foreach(var x in group.OrderBy(x=>x.At))
                {
                    var f=x.Forecast;
                    var fit=coherent?null:NativeFrozenActionCalibration.Fit(history,f.TargetKey,x.Model,x.At,f.Gross,f.Net,f.MeanUncertainty);
                    var distribution=coherent?NativeFrozenActionCalibration.FitCoherent(history,f.TargetKey,x.Model,x.At,
                        f.Gross,f.Net,f.MeanUncertainty,f.ObservedWorstLoss):null;
                    decimal? correctedGross=distribution?.Gross??fit?.Gross,correctedLower=distribution?.Lower??fit?.Lower;
                    bool use=correctedGross.HasValue&&correctedLower.HasValue&&
                        NativeFrozenActionCalibration.UseAdjustment(trials,f.TargetKey,x.Model,x.At);
                    adjusted.Add(new(x,fit,use,use?correctedGross!.Value:f.Gross,use?correctedLower!.Value:f.Lower){Coherent=distribution});
                    if(correctedGross.HasValue&&correctedLower.HasValue&&x.ActualGross.HasValue&&x.ActualNet.HasValue&&x.ActualAvailableAt.HasValue)
                        trials.Add(new(Id(x),f.TargetKey,x.Model,x.At,x.ActualAvailableAt.Value,
                            x.ActualGross.Value,x.ActualNet.Value,f.Gross>0m&&f.Lower>0m,correctedGross.Value>0m&&correctedLower.Value>0m));
                }
            }
            var candidates=new List<NRow>();var selection=new List<object>();var vetoReceipts=new List<object>();var forecastOfferReceipts=new List<object>();var pairedReceipts=new List<object>();var frontierReceipts=new List<object>();int changedFrontierValues=0;
            string expertMode=coherent?"V3_COHERENT_EXPERT":"V3_CAUSAL_EXPERT";
            var modes=stopRisk?new[]{"V3_JOINT_STOP_RESERVE"}:frontier?new[]{"V3_JOINT_FRONTIER_REGIME"}:paired?new[]{"V3_JOINT_PAIRED_REGIME"}:regime?new[]{"V3_JOINT_REGIME_VETO"}:joint?new[]{"V3_JOINT_CHAMPION","V3_JOINT_ALTERNATIVES"}:coherent?new[]{expertMode}:new[]{"V3_GUARDED_PRIOR","V3_GUARDED_LOCAL","V3_GUARDED_RELATIONAL",expertMode};
            foreach(var group in adjusted.GroupBy(x=>(x.Original.Symbol,x.Original.H)))
            {
                var market=input.Markets.Single(x=>x.Market.Name==group.Key.Symbol);int h=group.Key.H;
                var bars=market.Market.H1.ToDictionary(x=>x.CloseAt);
                var states=market.Market.H1.Select(b=>panel.State(group.Key.Symbol,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();
                var byAt=states.ToDictionary(x=>x.Origin+EurOffset);
                var paths=states.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
                var simulator=new XSimulator(input,market,evidence,funding,tape,clocks,spec.SourceSha256);
                var selectedHistory=new List<NativeSelectedActionFeedback>();
                if(!sharedPairHistory.TryGetValue(group.Key,out var pairHistory))sharedPairHistory.Add(group.Key,pairHistory=new());
                string PairKey(XScored x)=>x.Side+"/"+x.Role;
                if(!frontierHistory.TryGetValue(group.Key,out var economicHistory))frontierHistory.Add(group.Key,economicHistory=new());
                string MonetaryBasis=NativeActionTargets.Hash(market.Market.DatedDevelopment!.Contract with{ObservedAtUtcMs=0});
                string PolicyKey(XScored x)=>NativeActionTargets.Hash(new{x.Model,x.Forecast.TargetKey,MonetaryBasis});
                foreach(var origin in group.GroupBy(x=>x.Original.At).OrderBy(x=>x.Key))
                {
                    long at=origin.Key;var state=byAt[at];
                    var raw=paths.Where(x=>x.AvailableAt+EurOffset<at&&x.State.Origin<state.Origin).TakeLast(168).ToArray();
                    if(raw.Length<24||raw.Select(x=>x.AvailableAt/InfoDay).Distinct().Count()<5)
                        throw new InvalidDataException("V3_FROZEN_GEOMETRY_SUPPORT");
                    var grid=XGrid(JWeights(raw,state,false)).Where(x=>NEligible(market,x.Geometry.Side)).ToArray();
                    var offers=new List<(V3Adjusted A,NRow Row)>();
                    foreach(var a in origin)
                    {
                        var x=a.Original;var f=x.Forecast;
                        var matching=grid.Where(g=>g.Role==x.Role&&g.Geometry.Side==x.Side&&g.Geometry.Target==x.Target&&g.Geometry.Risk==x.Risk).ToArray();
                        if(matching.Length!=1||simulator.Action(state,h,matching[0],2).ComparableTargetKey!=f.TargetKey)
                            throw new InvalidDataException("V3_FROZEN_GEOMETRY_IDENTITY");
                        var g=matching[0].Geometry with {ExpectedBars=f.MeanHeldHours};
                        var nf=new NForecast(g,f.Gross,f.Spread,f.Slippage,f.Conversion,f.Commission,f.Funding,f.Net,
                            f.MeanUncertainty,f.MeanLoss,f.ObservedWorstLoss,f.Rows,f.Days,f.LatestAvailableAt);
                        var row=TRow(evidence,market,state,h,x.Phase,"V3_GUARDED_"+x.Model.Substring(7),nf,0m,null,null);
                        if(row.Selected!=x.Selected)throw new InvalidDataException("V3_FROZEN_SELECTION_PARITY");
                        if(!coherent)candidates.Add(row);
                        var corrected=nf;
                        if(coherent&&a.AdjustmentAuthorized&&a.Coherent is {} d)
                        {
                            corrected=nf with{Gross=d.Gross,Net=d.Net,Uncertainty=d.Uncertainty,MeanLoss=d.MeanLoss,
                                ObservedWorstLoss=d.ConservativeLossProxy,LatestEvidenceAt=Math.Max(f.LatestAvailableAt,d.LatestAvailableAt),
                                AggregateDebitCorrection=d.AggregateDebitCorrection,ConditionalDistributionIdentity=d.EvidenceIdentity};
                            // Keep source component estimates unchanged. Reconcile
                            // the original aggregate debit plus explicit correction.
                            if(Math.Abs(corrected.Gross-corrected.Net-
                                (f.Gross-f.Net+d.AggregateDebitCorrection))>1e-18m||
                                corrected.Lower!=a.Lower||corrected.LatestEvidenceAt>=at)
                                throw new InvalidDataException("V3_COHERENT_FORECAST_IDENTITY");
                        }
                        var choice=TRow(evidence,market,state,h,x.Phase,expertMode,
                            coherent?corrected:nf with {ExpectedIntentValue=a.Lower},0m,null,null);
                        if(joint)forecastOfferReceipts.Add(new{ForecastIdentity=Id(x),x.At,x.Symbol,x.H,x.Model,x.Side,x.Risk,x.Target,x.Role,
                            a.AdjustmentAuthorized,choice.Selected,choice.SelectionStatus,PositiveGross=a.Gross>0m,
                            RetainedForExpertRanking=choice.Selected&&a.Gross>0m,a.Gross,a.Lower,
                            choice.Forecast.ConditionalDistributionIdentity,choice.Forecast.LatestEvidenceAt});
                        if(frontier&&x.ActualGross.HasValue&&x.ActualNet.HasValue&&x.ActualAvailableAt.HasValue)
                        {
                            var action=simulator.Action(state,h,matching[0],2);
                            economicHistory.Add(new(Id(x),PolicyKey(x),action.Identity,spec.Label,x.At,x.ActualAvailableAt.Value,
                                x.Risk,x.Target,state.Features,corrected.Gross,corrected.Net,x.ActualGross.Value,x.ActualNet.Value));
                        }
                        if(choice.Selected&&a.Gross>0m)offers.Add((a,choice));
                    }
                    NativePairedRegimeState? pairState=paired?NativePairedRegimeMemory.State(state.Features):null;
                    if(pairState is not null)
                    {
                        // All known labels in the frozen roster, even if no
                        // current offer passes. Compare excludes every label
                        // whose actual availability is at or after decision.
                        foreach(var a in origin)
                        {
                            var x=a.Original;
                            if(x.ActualGross.HasValue&&x.ActualNet.HasValue&&x.ActualAvailableAt.HasValue)
                                pairHistory.Add(new(Id(x),spec.Label,PairKey(x),NativeActionTargets.Hash(new{x.Side,x.Target,x.Risk,x.Forecast.TargetKey}),
                                    x.At,x.ActualAvailableAt.Value,pairState,x.ActualGross.Value,x.ActualNet.Value));
                        }
                    }
                    if(offers.Count==0)continue;
                    var best=offers.OrderByDescending(x=>x.A.Lower).ThenByDescending(x=>x.A.Gross)
                        .ThenBy(x=>x.Row.ReservedRisk).ThenBy(x=>x.A.Original.Model,StringComparer.Ordinal).First();
                    if(frontier)
                    {
                        // Same physical offer deduplication as original JOINT
                        // ALTERNATIVES. Keep all distinct geometries to finance,
                        // even if individually lower-ranked than the champion.
                        var physical=offers.GroupBy(x=>(x.Row.Forecast.Geometry.Side,x.Row.Forecast.Geometry.Risk,x.Row.Forecast.Geometry.Target))
                            .Select(g=>g.OrderByDescending(x=>x.A.Lower).ThenByDescending(x=>x.A.Gross)
                                .ThenBy(x=>x.Row.ReservedRisk).ThenBy(x=>x.A.Original.Model,StringComparer.Ordinal).First()).ToArray();
                        foreach(var x in physical)
                        {
                            var f=x.A.Original;
                            var delta=NativeFrontierRegimeFeedback.Assess(economicHistory,PolicyKey(f),f.Risk,f.Target,state.Features,at,spec.Label);
                            decimal prior=x.Row.Forecast.DecisionValue,value=prior+delta.Delta;
                            if(value!=prior)changedFrontierValues++;
                            var geometry=grid.Single(g=>g.Role==f.Role&&g.Geometry.Side==f.Side&&g.Geometry.Risk==f.Risk&&g.Geometry.Target==f.Target);
                            var action=simulator.Action(state,h,geometry,2);
                            candidates.Add(x.Row with{Model=modes[0],Forecast=x.Row.Forecast with{ExpectedIntentValue=value}});
                            frontierReceipts.Add(new{At=at,Symbol=f.Symbol,H=h,ForecastIdentity=Id(f),PolicyIdentity=PolicyKey(f),
                                GeometryIdentity=action.Identity,f.Side,f.Risk,f.Target,OriginalValue=prior,AdjustedValue=value,Adjustment=delta});
                        }
                    }
                    else if(paired)
                    {
                        var baseAction=best.A.Original;
                        var evaluated=offers.Where(x=>PairKey(x.A.Original)!=PairKey(baseAction)&&
                            (x.A.Original.Side!=baseAction.Side||x.A.Original.Risk!=baseAction.Risk||x.A.Original.Target!=baseAction.Target))
                            .GroupBy(x=>PairKey(x.A.Original)).Select(g=>g.OrderByDescending(x=>x.A.Lower)
                                .ThenBy(x=>Id(x.A.Original),StringComparer.Ordinal).First())
                            .Select(x=>(Offer:x,Verdict:NativePairedRegimeMemory.Compare(pairHistory,PairKey(baseAction),
                                PairKey(x.A.Original),pairState,at,spec.Label))).ToArray();
                        var winner=evaluated.Where(x=>x.Verdict.Switch).OrderByDescending(x=>x.Verdict.NetAdjusted)
                            .ThenByDescending(x=>x.Verdict.GrossAdjusted).ThenByDescending(x=>x.Offer.A.Lower)
                            .ThenBy(x=>Id(x.Offer.A.Original),StringComparer.Ordinal).ToArray();
                        var chosen=winner.Length>0?winner[0].Offer:best;
                        candidates.Add(chosen.Row with{Model=modes[0]});
                        pairedReceipts.Add(new{At=at,Symbol=baseAction.Symbol,H=h,State=pairState,
                            BaselineIdentity=Id(baseAction),ChosenIdentity=Id(chosen.A.Original),BaselineSide=baseAction.Side,
                            ChosenSide=chosen.A.Original.Side,Switched=winner.Length>0,
                            Comparisons=evaluated.Select(x=>new{Identity=Id(x.Offer.A.Original),Action=PairKey(x.Offer.A.Original),x.Verdict}),
                            ActualOutcomeNotUsed=true});
                    }
                    else if(regime)
                    {
                        var chosen=best.A.Original;
                        string? shape=NativeSelectedActionRegime.State(chosen.Side,state.Features);
                        var veto=NativeSelectedActionRegime.Assess(selectedHistory,chosen.Side,shape,at);
                        vetoReceipts.Add(new{At=at,Symbol=chosen.Symbol,H=h,chosen.Side,Regime=shape,Verdict=veto,
                            ForecastIdentity=Id(chosen),OriginalChampionRetained=!veto.Veto});
                        if(!veto.Veto)candidates.Add(best.Row with{Model=modes[0]});
                        // The fixed champion population supplies authentic
                        // action labels even after a veto; no simulated fill
                        // is relabeled, no future label enters Assess.
                        if(shape is not null&&chosen.ActualGross.HasValue&&chosen.ActualNet.HasValue&&chosen.ActualAvailableAt.HasValue)
                            selectedHistory.Add(new(Id(chosen),chosen.Side,shape,at,chosen.ActualAvailableAt.Value,
                                chosen.ActualGross.Value,chosen.ActualNet.Value));
                    }
                    else if(joint)
                    {
                        // Same guarded mature forecast population, same common finance.
                        // Preserve all distinct executable geometries until the portfolio frontier.
                        if(!stopRisk)candidates.Add(best.Row with{Model=modes[0]});
                        var distinct=offers.GroupBy(x=>(x.Row.Forecast.Geometry.Side,x.Row.Forecast.Geometry.Risk,x.Row.Forecast.Geometry.Target))
                            .Select(g=>g.OrderByDescending(x=>x.A.Lower).ThenByDescending(x=>x.A.Gross)
                                .ThenBy(x=>x.Row.ReservedRisk).ThenBy(x=>x.A.Original.Model,StringComparer.Ordinal).First());
                        foreach(var alternative in distinct)candidates.Add(alternative.Row with{Model=modes[stopRisk?0:1]});
                    }
                    else candidates.Add(best.Row);
                    selection.Add(new{At=at,Symbol=group.Key.Symbol,H=h,Expert=best.A.Original.Model,
                        best.A.AdjustmentAuthorized,best.A.Gross,best.A.Lower,Alternatives=offers.Count,
                        ConditionalDistributionIdentity=best.Row.Forecast.ConditionalDistributionIdentity,
                        ExpectedNet=best.Row.Forecast.Net,ExpectedLoss=best.Row.Forecast.MeanLoss,
                        LossProxy=best.Row.Forecast.ObservedWorstLoss,ActualOutcomeNotUsed=true});
                }
            }
            if(!coherent&&candidates.Count(x=>x.Model!=expertMode)!=scores.Length||
                coherent&&!joint&&candidates.Any(x=>x.Model!=expertMode))throw new InvalidDataException("V3_FROZEN_ROSTER");
            // Store compact distribution receipts rather than every residual
            // scenario repeatedly. Exact input scores remain digest-bound.
            if(coherent)
                XWriteShards(local,"calibration",adjusted.Select(a=>new {a.Original,a.AdjustmentAuthorized,a.Gross,a.Lower,
                    Distribution=a.Coherent is {} d?new {d.Gross,d.Debit,d.Net,d.AggregateDebitCorrection,d.MeanLoss,
                        d.EmpiricalWorstLoss,d.ConservativeLossProxy,d.Uncertainty,d.PositiveProbability,d.Q10,d.Q50,d.Q90,
                        d.Rows,d.Days,d.EffectiveDaysProxy,d.LatestAvailableAt,d.EvidenceIdentity}:null}));
            else XWriteShards(local,"calibration",adjusted);
            File.WriteAllBytes(Path.Combine(local,"expert-selection.json"),JsonSerializer.SerializeToUtf8Bytes(selection,Json));
            if(joint)XWriteShards(local,"forecast-offer-identity",forecastOfferReceipts);
            if(frontier)XWriteShards(local,"frontier-regime",frontierReceipts);
            if(paired)File.WriteAllBytes(Path.Combine(local,"paired-regime.json"),JsonSerializer.SerializeToUtf8Bytes(pairedReceipts,Json));
            if(regime)File.WriteAllBytes(Path.Combine(local,"regime-veto.json"),JsonSerializer.SerializeToUtf8Bytes(vetoReceipts,Json));
            // No policy replay when the new objective is unchanged on the
            // exact original alternative roster; compare the conserved book.
            var risk=stopRisk?V3StopReserveEvidence.Load(m.StopWitnessDirectory!,m.StopWitnessIndexSha256!,spec.Label,spec.SourceSha256):null;
            var books=frontier&&changedFrontierValues==0?null:NRunBooks(input,evidence,candidates.ToArray(),local,modes,tape,funding,FactorialFileSha(manifestPath),
                additionalPriceCostFloor:risk is null?null:risk.Entry,
                additionalHeldPriceCostFloor:risk is null?null:risk.Held,
                registeredStartAt:plan.SelectionFrom,requestedCosts:m.RecoveryAffectedBooks?.GetValueOrDefault(spec.Label),
                currentLiquidationRisk:true,activeHeldProtection:true,
                heldValuationRecovery:recovery is null?null:recovery.RecoverJointHeldMark,
                executionControl:joint,combinedSearchWidth:m.JointSearchWidth,combinedRequireOccupancy:!joint);
            results.Add(new{Source=spec.Label,SourceSha256=spec.SourceSha256,FrozenForecasts=scores.Length,
                AdjustedSupported=adjusted.Count(x=>x.Adjustment is not null||x.Coherent is not null),AdjustedAuthorized=adjusted.Count(x=>x.AdjustmentAuthorized),
                ExpertSelected=selection.Count,FrozenSelectionParity=true,ChangedFrontierValues=changedFrontierValues,
                JointCandidateCounts=joint?candidates.GroupBy(x=>x.Model).ToDictionary(g=>g.Key,g=>g.Count()):null,OriginalBooks=original.GetProperty("Book").Clone(),
                Books=books,StopReserveEvidence=risk?.Receipt(),OriginalForecastsRefitted=0,OriginalPoliciesReplayed=0,ManagementEconomicComparisonCertified=false});
        }
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=m.Study,
            ManifestSha256=FactorialFileSha(manifestPath),Sources=results,OriginalPoliciesReplayed=0,
            OriginalPredictorsRefitted=0,OriginalLabelsRegenerated=0,Orders=0,SourceBrokerRequests=0,CloudActivated=false,
            IndependentConfirmation=false,ContinuousDrawdownCertified=false,ExactCoveredHeldValuationRepair=m.RecoverHeldCoveredValuations,ClosedCoveredHeldValuationRepair=m.RecoverClosedCoveredValuations},Json));return 0;
    }
}
