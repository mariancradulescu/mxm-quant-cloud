using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string TransferStudy="OWNER_MONETARY_SUPPORT_REGIME_TRANSFER_1";
    sealed record TProfile(string Name,string Construction,bool Context,bool Robust=false,bool OwnPrice=false,bool Productivity=false);
    sealed record TFrozenSelection(string Phase,int H,string Model,string Symbol,long At,int Side,decimal Target,decimal Risk,
        decimal Net,decimal Uncertainty,long LatestEvidenceAt,bool Selected,decimal Margin,decimal ReservedRisk);
    static string TTextSha(string text)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    static TProfile[] TProfiles()=>new[]{
        new TProfile("NET_PRIOR_RAW","RAW168_THEN_COMMON",false),
        new TProfile("NET_CONTEXT_RAW","RAW168_THEN_COMMON",true),
        new TProfile("NET_PRIOR_COMMON168","COMMON168",false),
        new TProfile("NET_CONTEXT_COMMON168","COMMON168",true),
        new TProfile("NET_PRIOR_336H","COMMON168_336H",false),
        new TProfile("NET_CONTEXT_336H","COMMON168_336H",true),
        new TProfile("NET_CONTEXT_ROBUST_336H","COMMON168_336H",true,true),
        new TProfile("NET_PRODUCTIVITY_336H","COMMON168_336H",true,Productivity:true),
        new TProfile("NET_PRIOR_OWN_PRICE_336H","COMMON168_336H",false,OwnPrice:true)};
    static NRow TRow(EerEvidence evidence,EerMarket market,NativePartialPriceState state,int h,string phase,
        string mode,NForecast forecast,decimal priorNet,JPath? actual,NHistory? future)
    {
        long at=state.Origin+EurOffset;var current=NCurrent(evidence,market,at,2)
            ??throw new InvalidDataException("TRANSFER_CURRENT_MONETARY_FRAME");
        decimal units=market.Market.DatedDevelopment!.Contract.MinimumUnits;
        var g=forecast.Geometry;
        decimal stop=state.Anchor-g.Side*g.Risk*state.Scale,target=state.Anchor+g.Side*g.Target*state.Scale;
        decimal? risk=null,immediate=null;
        if(stop>0m&&target>0m)
        {
            var bracket=NativeExecutableEconomics.Bracket(current,g.Side,units,stop,target,
                current.LiquidationSlippagePerSide??0m,current.LiquidationSlippagePerSide??0m);
            if(g.Side*(bracket.Entry-stop)>0m&&g.Side*(target-bracket.Entry)>0m&&bracket.RiskEur>0m)risk=bracket.RiskEur;
            immediate=-NativeExecutableEconomics.EstimateNet(current,current,g.Side,units,bracket.Entry,
                g.Side>0?current.Bid:current.Ask,current.LiquidationSlippagePerSide??0m);
        }
        bool selected=NEligible(market,g.Side)&&risk.HasValue&&forecast.DecisionValue>0m;
        var realized=actual is null?null:JRealize(actual,g.Side,g.Target,g.Risk);
        return new(phase,h,mode,state.Symbol,at,state,forecast,priorNet,current.MarginPerUnit*units,risk,immediate,
            selected,!risk.HasValue?"INVALID_CURRENT_BRACKET":selected?"CONDITIONAL_SELECTED":"WAIT_EXPECTED_VALUE",
            realized,realized is null?null:future?.Money.Values[(g.Side,realized.Step,0)],
            realized is null?null:future?.Money.Values[(g.Side,realized.Step,2)]);
    }
    static (NForecast Forecast,object Audit) TRobust(NForecast[] source,JWeighted[] weights,Dictionary<long,NHistory> history,
        decimal margin,long at,string symbol,int h,string phase)
    {
        var best=NBest(source,margin);
        decimal PairedSe(NForecast alternative)
        {
            var paired=weights.Select(w=>{
                var m=history[w.Path.State.Origin].Money;
                var a=JRealize(w.Path,best.Geometry.Side,best.Geometry.Target,best.Geometry.Risk);
                var b=JRealize(w.Path,alternative.Geometry.Side,alternative.Geometry.Target,alternative.Geometry.Risk);
                return (w.Weight,Day:(w.Path.AvailableAt+EurOffset)/InfoDay,
                    Difference:m.Values[(best.Geometry.Side,a.Step,2)].Net-m.Values[(alternative.Geometry.Side,b.Step,2)].Net);
            }).GroupBy(x=>x.Day).Select(g=>(Mean:g.Sum(x=>x.Weight*x.Difference)/g.Sum(x=>x.Weight),Weight:g.Sum(x=>x.Weight))).ToArray();
            return NClusterStandardError(paired);
        }
        var se=source.ToDictionary(x=>x,PairedSe);
        var equivalent=source.Where(x=>x==best||x.Lower>0m&&best.Net-x.Net<=se[x]).ToArray();
        var chosen=best.Lower<=0m?best:equivalent.OrderBy(x=>(margin+x.ObservedWorstLoss)*x.Geometry.ExpectedBars)
            .ThenByDescending(x=>x.Lower).ThenBy(x=>x.Geometry.Risk).ThenBy(x=>x.Geometry.Target).ThenByDescending(x=>x.Geometry.Side).First();
        string Signature(NForecast f)=>TTextSha(string.Join("|",weights.Select(w=>{
            var y=JRealize(w.Path,f.Geometry.Side,f.Geometry.Target,f.Geometry.Risk);
            return history[w.Path.State.Origin].Money.Values[(f.Geometry.Side,y.Step,2)].Net.ToString(CultureInfo.InvariantCulture);
        })));
        decimal effectiveRows=SEss(weights.Select(w=>w.Weight));
        decimal effectiveDays=SEss(weights.GroupBy(w=>w.Path.AvailableAt/InfoDay).Select(g=>g.Sum(w=>w.Weight)));
        return(chosen,new{At=at,Symbol=symbol,H=h,Phase=phase,NominalAlternatives=source.Length,
            DistinctMonetaryOutcomeVectors=source.Select(Signature).Distinct().Count(),
            EffectiveRows=effectiveRows,EffectiveDays=effectiveDays,EquivalentCandidates=equivalent.Length,
            ChoiceChanged=chosen!=best,SideChanged=chosen.Geometry.Side!=best.Geometry.Side,
            EstimatedNetDifference=chosen.Net-best.Net,PairedDaySe=se[chosen],
            BaselineNet=best.Net,ChosenNet=chosen.Net,
            BaselineCapitalBars=(margin+best.ObservedWorstLoss)*best.Geometry.ExpectedBars,
            ChosenCapitalBars=(margin+chosen.ObservedWorstLoss)*chosen.Geometry.ExpectedBars,
            SameCausalObservations=true,ConfidenceBoundCertified=false,
            Rule="positive existing objective; paired-day one-SE materiality; smallest estimated capital-bars; no retuning"});
    }
    public static int MonetaryTransferProof()
    {
        MonetarySupportProof();JointNetProof();
        var x=new NativePartialPriceState("X",100,1m,1m,new decimal?[9]{.2m,null,null,null,null,null,null,null,null});
        var p=new JPath(x,200,new[]{new JBar(.2m,.4m,-.3m)},.4m,.3m);
        if(JWeights(new[]{p},x,false).Length!=1||NativePartialPriceModel.Supports(x,3))
            throw new InvalidDataException("TRANSFER_PRIOR_REQUIRES_NO_UNUSED_FEATURE_IMPUTATION");
        if(TProfiles().Any(p=>p.Context&&p.OwnPrice)||TProfiles().Select(p=>p.Name).Distinct().Count()!=9)
            throw new InvalidDataException("TRANSFER_REGISTERED_COMPARISON_SCOPE");
        return 0;
    }
    static NRow[] TFrozenRows(EerInput input,EerEvidence evidence,string selectedPath,List<object> parity)
    {
        var frozen=JsonSerializer.Deserialize<TFrozenSelection[]>(File.ReadAllBytes(selectedPath),Json)!
            .Where(x=>x.Model=="NET_CONTEXT"&&x.Selected).ToArray();
        if(frozen.Length!=330)throw new InvalidDataException("TRANSFER_FROZEN_SELECTED_IDENTITIES");
        var panel=new NativePartialPricePanel(input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)));
        var rows=new List<NRow>();
        foreach(var group in frozen.GroupBy(x=>(x.Symbol,x.H)))
        {
            var market=input.Markets.Single(m=>m.Market.Name==group.Key.Symbol);int h=group.Key.H;
            var bars=market.Market.H1.ToDictionary(b=>b.CloseAt);
            var states=market.Market.H1.Select(b=>panel.State(group.Key.Symbol,b.CloseAt,b.CloseAt+EurOffset))
                .OfType<NativePartialPriceState>().Where(x=>x.Features.Take(5).All(f=>f.HasValue)).ToArray();
            var history=states.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
            var money=new Dictionary<long,NHistory>();
            foreach(var path in history)
            {
                var q=JQuotes(evidence,group.Key.Symbol,path.State.Origin+EurOffset,h);
                var m=q is null?null:JMoneyBoth(evidence,market,q,path.State.Origin+EurOffset,h,out _);
                if(m is not null)money.Add(path.State.Origin,new(path,m));
            }
            foreach(var f in group)
            {
                var state=states.Single(x=>x.Origin+EurOffset==f.At);
                // Frozen forecast parity is not a new policy: explicitly keep historical RAW168.
                var train=XSelectSupport(history.Where(x=>x.AvailableAt+EurOffset<f.At&&x.State.Origin<state.Origin),
                    x=>money.ContainsKey(x.State.Origin),false);
                var w=JWeights(train,state,true);
                var forecast=NEstimate(w,money,JEstimate(w,f.Side,f.Target,f.Risk),f.At);
                var row=TRow(evidence,market,state,h,f.Phase,"FROZEN_CONTEXT_NATIVE_STOP",forecast,0m,
                    JReadPath(panel,bars,state,h),money.GetValueOrDefault(state.Origin));
                if(!row.Selected||Math.Abs(row.Forecast.Net-f.Net)>1e-18m||Math.Abs(row.Forecast.Uncertainty-f.Uncertainty)>1e-15m||
                    row.Forecast.LatestEvidenceAt!=f.LatestEvidenceAt||row.Margin!=f.Margin||Math.Abs(row.ReservedRisk-f.ReservedRisk)>1e-18m)
                    throw new InvalidDataException("TRANSFER_FROZEN_FORECAST_OR_RISK_CHANGED");
                rows.Add(row);
            }
        }
        parity.Add(new{Selected=frozen.Length,Reconstructed=rows.Count,ForecastGeometrySelectionRiskExact=true,
            ForecastsReoptimized=false,FrozenSelectionBlob="4a3b7617ce80d0e9dd03c125b6fcbf19fa68f340/selected-opportunities.json"});
        return rows.ToArray();
    }
    public static int RunMonetaryTransfer(string manifestPath,string output)
    {
        var sw=Stopwatch.StartNew();
        var manifest=JsonSerializer.Deserialize<SManifest>(File.ReadAllBytes(manifestPath),Json)!;
        string dir=Path.GetDirectoryName(Path.GetFullPath(output))!;Directory.CreateDirectory(dir);
        var studies=new List<object>();var parity=new List<object>();
        foreach(var spec in manifest.Sources)
        {
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("TRANSFER_SOURCE_SHA");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(spec.Plan),Json)!;
            if(plan.Start!=input.Start||plan.End!=input.End||plan.EvidenceManifestSha256!=input.EvidenceManifestSha256||
                plan.SourceProtocolSha256!=input.ProtocolSha256)throw new InvalidDataException("TRANSFER_PROTOCOL_BINDING");
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            string localDir=Path.Combine(dir,spec.Label);Directory.CreateDirectory(localDir);
            if(spec.Label=="CURRENT_EXPOSED")
            {
                // A new execution-evidence hypothesis only. No November forecast,
                // grid, weighting, support bank or selection is reoptimized.
                var fixedRows=TFrozenRows(input,evidence,manifest.FrozenSelection,parity);
                var book=NRunBooks(input,evidence,fixedRows,localDir,new[]{"FROZEN_CONTEXT_NATIVE_STOP"},tape);
                studies.Add(new{Source=spec.Label,SourceSha256=spec.SourceSha256,Book=book,FrozenForecasts=true,
                    NewExecutionHypothesis="conserved native stop-side events and later executable quote; existing Core stop guard",
                    IndependentConfirmation=false});
                continue;
            }
            if(spec.Label!="EARLIER_13W_EXPOSED")throw new InvalidDataException("TRANSFER_UNREGISTERED_SOURCE");
            var series=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
            var panel=new NativePartialPricePanel(series);var allRows=new List<NRow>();var coverage=new Dictionary<string,long>();
            var support=new List<object>();var robustness=new List<object>();var features=new List<object>();
            void Count(string s)=>coverage[s]=coverage.GetValueOrDefault(s)+1;
            foreach(var market in input.Markets)
            {
                string symbol=market.Market.Name;var bars=market.Market.H1.ToDictionary(b=>b.CloseAt);
                var ownStates=market.Market.H1.Select(b=>panel.State(symbol,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();
                var fullStates=ownStates.Where(x=>x.Features.Take(5).All(f=>f.HasValue)).ToArray();
                features.Add(new{Symbol=symbol,Bars=market.Market.H1.Length,OwnStates=ownStates.Length,FullStates=fullStates.Length,
                    MissingColumns=Enumerable.Range(0,5).Select(c=>new{Column=c,Missing=ownStates.Count(x=>x.Features[c] is null)}),
                    OwnPriceGateChangesUnusedFeaturesOnly=true,UnknownFeaturesImputed=false});
                foreach(int h in new[]{1,2})
                {
                    var allHistory=ownStates.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
                    var fullHistory=allHistory.Where(x=>x.State.Features.Take(5).All(f=>f.HasValue)).ToArray();
                    var money=new Dictionary<long,NHistory>();
                    foreach(var path in allHistory)
                    {
                        var quotes=JQuotes(evidence,symbol,path.State.Origin+EurOffset,h);
                        var m=quotes is null?null:JMoneyBoth(evidence,market,quotes,path.State.Origin+EurOffset,h,out _);
                        if(m is not null)money.Add(path.State.Origin,new(path,m));
                    }
                    var common=money.Keys.ToHashSet();
                    foreach(var profile in TProfiles())
                    foreach(var x in profile.OwnPrice?ownStates:fullStates)
                    {
                        long at=x.Origin+EurOffset,end=x.Origin+h*InfoHour;
                        if(at<plan.SelectionFrom||at>=plan.End||end>=plan.End||at<plan.EvaluationFrom&&end>=plan.EvaluationFrom)continue;
                        string phase=at<plan.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED",key=profile.Name+"/"+phase+"/H"+h;
                        Count(key+"/REQUESTED");
                        var raw=(profile.OwnPrice?allHistory:fullHistory).Where(p=>p.AvailableAt+EurOffset<at&&p.State.Origin<x.Origin).ToArray();
                        var train=SSelect(raw,common,at,profile.Construction);
                        if(train.Length<24||train.Select(p=>(p.AvailableAt+EurOffset)/InfoDay).Distinct().Count()<5)
                        {Count(key+"/MATURE_MONETARY_SUPPORT_INSUFFICIENT");continue;}
                        var current=NCurrent(evidence,market,at,2);
                        if(current is null){Count(key+"/CURRENT_MONETARY_CONTEXT_UNKNOWN");continue;}
                        var w=JWeights(train,x,profile.Context);var pw=JWeights(train,x,false);
                        var grid=NGrid(w).Where(g=>NEligible(market,g.Side)).ToArray();
                        if(grid.Length==0){Count(key+"/GEOMETRY_UNKNOWN");continue;}
                        decimal margin=current.MarginPerUnit*market.Market.DatedDevelopment!.Contract.MinimumUnits;
                        var estimates=grid.Select(g=>NEstimate(w,money,g,at)).ToArray();
                        NForecast forecast;
                        if(profile.Robust)
                        {
                            var robust=TRobust(estimates,w,money,margin,at,symbol,h,phase);
                            forecast=robust.Forecast;robustness.Add(robust.Audit);
                        }
                        else forecast=NBest(estimates,margin,profile.Productivity);
                        // Current selection is completed before attaching future report targets.
                        var actual=JReadPath(panel,bars,x,h);
                        var row=TRow(evidence,market,x,h,phase,profile.Name,forecast,
                            NEstimate(pw,money,forecast.Geometry,at).Net,actual,money.GetValueOrDefault(x.Origin));
                        allRows.Add(row);Count(key+"/EVALUABLE");if(row.Selected)Count(key+"/SELECTED");
                        support.Add(new{profile.Name,Symbol=symbol,H=h,At=at,Phase=phase,Rows=train.Length,
                            RawMaturedRows=raw.Length,Days=train.Select(p=>p.AvailableAt/InfoDay).Distinct().Count(),
                            EffectiveRows=SEss(w.Select(w=>w.Weight)),
                            EffectiveDays=SEss(w.GroupBy(w=>w.Path.AvailableAt/InfoDay).Select(g=>g.Sum(w=>w.Weight))),
                            OldestHours=(at-train.Min(p=>p.State.Origin))/(decimal)InfoHour,
                            NewestHours=(at-train.Max(p=>p.State.Origin))/(decimal)InfoHour,row.Selected});
                    }
                }
                Console.WriteLine("MONETARY_TRANSFER_SYMBOL_COMPLETE "+symbol);
            }
            File.WriteAllBytes(Path.Combine(localDir,"features.json"),JsonSerializer.SerializeToUtf8Bytes(features,Json));
            File.WriteAllBytes(Path.Combine(localDir,"robustness.json"),JsonSerializer.SerializeToUtf8Bytes(robustness,Json));
            foreach(var group in support.Cast<object>().Select(x=>JsonSerializer.SerializeToElement(x,Json)).GroupBy(x=>x.GetProperty("Name").GetString()))
                File.WriteAllBytes(Path.Combine(localDir,"support-"+group.Key+".json"),JsonSerializer.SerializeToUtf8Bytes(group.ToArray(),Json));
            File.WriteAllBytes(Path.Combine(localDir,"decision-roster.json"),JsonSerializer.SerializeToUtf8Bytes(allRows.Select(x=>new{
                x.Phase,x.H,x.Model,x.Symbol,x.At,x.Selected,x.SelectionStatus,Side=x.Forecast.Geometry.Side,
                x.Forecast.Geometry.Target,x.Forecast.Geometry.Risk,x.Forecast.Net,x.Forecast.Uncertainty,
                x.Forecast.MatureRows,x.Forecast.MatureDays,x.Forecast.LatestEvidenceAt,x.Margin,x.ReservedRisk,
                DiagnosticNetS2=x.Money2?.Net,ActualStep=x.Actual?.Step,PriorNetSameTarget=x.PriorNetSameTarget}),Json));
            var books=NRunBooks(input,evidence,allRows.ToArray(),localDir,TProfiles().Select(p=>p.Name).ToArray(),tape);
            var metrics=allRows.GroupBy(x=>(x.Model,x.Phase,x.H)).Select(g=>new{g.Key.Model,g.Key.Phase,g.Key.H,Metrics=NMetrics(g.ToArray())}).ToArray();
            File.WriteAllBytes(Path.Combine(localDir,"opportunities.json"),JsonSerializer.SerializeToUtf8Bytes(metrics,Json));
            studies.Add(new{Source=spec.Label,SourceSha256=spec.SourceSha256,Range=new{plan.Start,plan.SelectionFrom,plan.EvaluationFrom,plan.End},
                Book=books,Coverage=coverage,FeatureInventory=features,
                AdditionalOwnPriceStatesAreNotPairedWithMissingContextStates=true,IndependentConfirmation=false});
        }
        sw.Stop();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=TransferStudy,Sources=studies,FrozenForecastParity=parity,
            ManifestSha256=FactorialFileSha(manifestPath),MinimumRows=24,MinimumDays=5,
            Profiles=TProfiles(),NoRetrospectiveWinnerPromotion=true,AllPeriodsAlreadyExposed=true,
            NoCapitalResetWithinSource=true,CapitalAcrossSeparateExperimentsNotAdditive=true,
            FutureAvailabilityUsedForSelection=false,ContinuousDrawdownCertified=false,
            NativeSeconds=sw.Elapsed.TotalSeconds,PeakWorkingSetBytes=Process.GetCurrentProcess().PeakWorkingSet64,
            IndependentConfirmation=false,Orders=0,SourceBrokerRequests=0,CloudActivated=false},Json));
        return 0;
    }
}
