using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string V3CausalExpertStudy="OWNER_V3_CAUSAL_EXPERT_ACTIVE_PROTECTION_1";
    sealed record V3Manifest(SSource[] Sources,string FrozenDirectory,string Study);
    sealed record V3Adjusted(XScored Original,NativeFrozenActionAdjustment? Adjustment,bool AdjustmentAuthorized,decimal Gross,decimal Lower);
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
        return JointNetProof();
    }
    public static int RunV3CausalExpert(string manifestPath,string output)
    {
        var m=JsonSerializer.Deserialize<V3Manifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(m.Study!=V3CausalExpertStudy||m.Sources.Length!=2)throw new InvalidDataException("V3_FROZEN_SCOPE");
        Directory.CreateDirectory(output);var results=new List<object>();
        using var frozen=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(m.FrozenDirectory,"summary.json")));
        if(frozen.RootElement.GetProperty("Study").GetString()!=CompatibleActionStudy)throw new InvalidDataException("V3_REFERENCE_STUDY");
        foreach(var spec in m.Sources)
        {
            var original=frozen.RootElement.GetProperty("Sources").EnumerateArray().Single(x=>x.GetProperty("Source").GetString()==spec.Label);
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256||original.GetProperty("SourceSha256").GetString()!=spec.SourceSha256)
                throw new InvalidDataException("V3_FROZEN_SOURCE");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(spec.Plan),Json)!;
            if(plan.Start!=input.Start||plan.End!=input.End||plan.EvidenceManifestSha256!=input.EvidenceManifestSha256||
                plan.SourceProtocolSha256!=input.ProtocolSha256)throw new InvalidDataException("V3_FROZEN_PROTOCOL");
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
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
                    var fit=NativeFrozenActionCalibration.Fit(history,f.TargetKey,x.Model,x.At,f.Gross,f.Net,f.MeanUncertainty);
                    bool use=fit is not null&&NativeFrozenActionCalibration.UseAdjustment(trials,f.TargetKey,x.Model,x.At);
                    adjusted.Add(new(x,fit,use,use?fit!.Gross:f.Gross,use?fit!.Lower:f.Lower));
                    if(fit is not null&&x.ActualGross.HasValue&&x.ActualNet.HasValue&&x.ActualAvailableAt.HasValue)
                        trials.Add(new(Id(x),f.TargetKey,x.Model,x.At,x.ActualAvailableAt.Value,
                            x.ActualGross.Value,x.ActualNet.Value,f.Gross>0m&&f.Lower>0m,fit.Gross>0m&&fit.Lower>0m));
                }
            }
            var candidates=new List<NRow>();var selection=new List<object>();
            var modes=new[]{"V3_GUARDED_PRIOR","V3_GUARDED_LOCAL","V3_GUARDED_RELATIONAL","V3_CAUSAL_EXPERT"};
            foreach(var group in adjusted.GroupBy(x=>(x.Original.Symbol,x.Original.H)))
            {
                var market=input.Markets.Single(x=>x.Market.Name==group.Key.Symbol);int h=group.Key.H;
                var bars=market.Market.H1.ToDictionary(x=>x.CloseAt);
                var states=market.Market.H1.Select(b=>panel.State(group.Key.Symbol,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();
                var byAt=states.ToDictionary(x=>x.Origin+EurOffset);
                var paths=states.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
                var simulator=new XSimulator(input,market,evidence,funding,tape,clocks,spec.SourceSha256);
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
                        candidates.Add(row);
                        var choice=TRow(evidence,market,state,h,x.Phase,modes[3],nf with {ExpectedIntentValue=a.Lower},0m,null,null);
                        if(choice.Selected&&a.Gross>0m)offers.Add((a,choice));
                    }
                    if(offers.Count==0)continue;
                    var best=offers.OrderByDescending(x=>x.A.Lower).ThenByDescending(x=>x.A.Gross)
                        .ThenBy(x=>x.Row.ReservedRisk).ThenBy(x=>x.A.Original.Model,StringComparer.Ordinal).First();
                    candidates.Add(best.Row);
                    selection.Add(new{At=at,Symbol=group.Key.Symbol,H=h,Expert=best.A.Original.Model,
                        best.A.AdjustmentAuthorized,best.A.Gross,best.A.Lower,Alternatives=offers.Count,
                        ActualOutcomeNotUsed=true});
                }
            }
            if(candidates.Count(x=>x.Model!=modes[3])!=scores.Length)throw new InvalidDataException("V3_FROZEN_ROSTER");
            XWriteShards(local,"calibration",adjusted);
            File.WriteAllBytes(Path.Combine(local,"expert-selection.json"),JsonSerializer.SerializeToUtf8Bytes(selection,Json));
            var books=NRunBooks(input,evidence,candidates.ToArray(),local,modes,tape,funding,FactorialFileSha(manifestPath),
                registeredStartAt:plan.SelectionFrom,currentLiquidationRisk:true,activeHeldProtection:true);
            results.Add(new{Source=spec.Label,SourceSha256=spec.SourceSha256,FrozenForecasts=scores.Length,
                AdjustedSupported=adjusted.Count(x=>x.Adjustment is not null),AdjustedAuthorized=adjusted.Count(x=>x.AdjustmentAuthorized),
                ExpertSelected=selection.Count,FrozenSelectionParity=true,OriginalBooks=original.GetProperty("Book").Clone(),
                Books=books,OriginalForecastsRefitted=0,OriginalPoliciesReplayed=0,ManagementEconomicComparisonCertified=false});
        }
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=m.Study,
            ManifestSha256=FactorialFileSha(manifestPath),Sources=results,OriginalPoliciesReplayed=0,
            OriginalPredictorsRefitted=0,OriginalLabelsRegenerated=0,Orders=0,SourceBrokerRequests=0,CloudActivated=false,
            IndependentConfirmation=false,ContinuousDrawdownCertified=false},Json));return 0;
    }
}
