using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string CombinedFrozenStudy="OWNER_NATIVE_ADAPTIVE_COMBINED_FROZEN_1";
    sealed record VCFManifest(SSource[] Sources,string FrozenDirectory,string Study,int SearchWidth);
    sealed record VCFScore(string Identity,string ComparableTargetKey,string Symbol,int Side,long Origin,decimal Units,
        int CostScenario,decimal Stop,decimal Target,int H,NativePooledOpportunityEstimate estimate,bool Selected,NativeAdaptiveVolumeWitness Volume);
    public static int RunAdaptiveCombinedFrozen(string manifestPath,string output)
    {
        var manifest=JsonSerializer.Deserialize<VCFManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(manifest.Study!=CombinedFrozenStudy||manifest.Sources.Length!=2||manifest.SearchWidth<1)throw new InvalidDataException("COMBINED_FROZEN_SCOPE");
        Directory.CreateDirectory(output);var reports=new List<object>();
        using var baseline=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(manifest.FrozenDirectory,"summary.json")));
        if(baseline.RootElement.GetProperty("Study").GetString()!=AdaptiveDomainStudy)throw new InvalidDataException("COMBINED_BASELINE_STUDY");
        foreach(var spec in manifest.Sources)
        {
            var watch=Stopwatch.StartNew();
            var old=baseline.RootElement.GetProperty("Sources").EnumerateArray().Single(s=>s.GetProperty("Source").GetString()==spec.Label);
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256||old.GetProperty("SourceSha256").GetString()!=spec.SourceSha256)
                throw new InvalidDataException("COMBINED_SOURCE");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(spec.Plan),Json)!;
            if(plan.Start!=input.Start||plan.End!=input.End||plan.EvidenceManifestSha256!=input.EvidenceManifestSha256||
                plan.SourceProtocolSha256!=input.ProtocolSha256)throw new InvalidDataException("COMBINED_PLAN");
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
            var panel=new NativePartialPricePanel(input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)));
            var clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(x=>x).ToArray();
            string frozen=Path.Combine(manifest.FrozenDirectory,spec.Label);
            string local=Path.Combine(output,spec.Label);Directory.CreateDirectory(local);
            var rows=new List<NRow>();
            var modes=new[]{"ADAPTIVE_DOMAIN_MIN_COMBINED_UTILITY_RISK","ADAPTIVE_DOMAIN_VOLUME_COMBINED_UTILITY_RISK"};
            long readScores=0,positiveScores=0;
            foreach(var market in input.Markets)
            {
                string symbol=market.Market.Name;
                if(market.Market.DatedDevelopment is not { } terms)continue;
                string symbolDir=Path.Combine(frozen,"symbols",NativeActionTargets.Hash(symbol));
                if(!File.Exists(Path.Combine(symbolDir,"scores-index.json")))throw new InvalidDataException("COMBINED_SCORE_INDEX");
                var scores=new List<VCFScore>();
                foreach(var j in XFrozenRows(symbolDir,"scores"))
                {
                    readScores++;
                    if(j.GetProperty("Selected").GetBoolean())
                        scores.Add(j.Deserialize<VCFScore>(Json)??throw new InvalidDataException("COMBINED_SCORE"));
                }
                positiveScores+=scores.Count;
                if(scores.Count==0)continue;
                var bars=market.Market.H1.ToDictionary(b=>b.CloseAt);
                var states=market.Market.H1.Select(b=>panel.State(symbol,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();
                var byOrigin=states.ToDictionary(x=>x.Origin);
                var simulator=new XSimulator(input,market,evidence,funding,tape,clocks,spec.SourceSha256);
                // Reconstruct price geometry only for conserved positive score origins.
                // No original monetary labels, forecasts or portfolio policy reexecuted.
                foreach(var horizon in scores.GroupBy(s=>s.H))
                {
                    int h=horizon.Key;
                    if(h is not (1 or 2))throw new InvalidDataException("COMBINED_HORIZON");
                    var paths=states.Where(s=>s.Origin+h*InfoHour<input.End).Select(s=>JReadPath(panel,bars,s,h)).OfType<JPath>().ToArray();
                    foreach(var origin in horizon.GroupBy(s=>s.Origin))
                    {
                        var state=byOrigin[origin.Key];long at=state.Origin+EurOffset;
                        var raw=paths.Where(p=>p.AvailableAt+EurOffset<at&&p.State.Origin<state.Origin).TakeLast(168).ToArray();
                        if(raw.Length<24||raw.Select(p=>p.AvailableAt/InfoDay).Distinct().Count()<5||
                            at<plan.SelectionFrom||at>=input.End||state.Origin+h*InfoHour>=input.End||
                            at<plan.EvaluationFrom&&state.Origin+h*InfoHour>=plan.EvaluationFrom)
                            throw new InvalidDataException("COMBINED_CAUSAL_ORIGIN");
                        string phase=at<plan.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                        var grid=XGrid(JWeights(raw,state,false)).Where(g=>NEligible(market,g.Geometry.Side)).ToArray();
                        foreach(var costGroup in origin.GroupBy(s=>s.CostScenario))
                        {
                            int cost=costGroup.Key;
                            if(cost is not (0 or 2))throw new InvalidDataException("COMBINED_COST");
                            var q=NCurrent(evidence,market,at,cost)??throw new InvalidDataException("COMBINED_MONETARY_FRAME");
                            foreach(var s in costGroup)
                            {
                                var estimate=s.estimate;
                                if(s.Symbol!=symbol||estimate.TargetKey!=s.ComparableTargetKey||estimate.At!=at||
                                    estimate.LatestAvailableAt>=at||estimate.LowerIntention<=0m||estimate.OccupiedMarginEurHours<=0m)
                                    throw new InvalidDataException("COMBINED_FROZEN_FORECAST_IDENTITY");
                                var matching=grid.Where(g=>g.Geometry.Side==s.Side)
                                    .Select(g=>(Geometry:g,Action:simulator.Action(state,h,g,cost) with {Units=s.Units}))
                                    .Where(x=>x.Action.Identity==s.Identity&&x.Action.ComparableTargetKey==s.ComparableTargetKey&&
                                        x.Action.Stop==s.Stop&&x.Action.Target==s.Target).ToArray();
                                if(matching.Length!=1)throw new InvalidDataException("COMBINED_GEOMETRY_EXACT_IDENTITY");
                                var a=matching[0].Action;var g=matching[0].Geometry;
                                var v=NativeAdaptiveVolumeDomain.Find(terms.Contract,terms.Margin,q,s.Side,s.Units,terms.Digest);
                                if(v is null||v!=s.Volume)throw new InvalidDataException("COMBINED_VOLUME_WITNESS");
                                var f=new NForecast(g.Geometry with {ExpectedBars=estimate.MeanHeldHours},
                                    estimate.Gross,estimate.Spread,estimate.Slippage,estimate.Conversion,estimate.Commission,
                                    estimate.SignedFunding,estimate.ConditionalNet,estimate.IntentionDayStandardError,
                                    estimate.MeanLoss,estimate.ObservedWorstLoss,estimate.Identities,estimate.Days,estimate.LatestAvailableAt)
                                {ExpectedIntentValue=estimate.LowerIntention,ExpectedCapitalHours=estimate.OccupiedMarginEurHours};
                                decimal slip=q.LiquidationSlippagePerSide??0m;
                                var bracket=NativeExecutableEconomics.Bracket(q,a.Side,a.Units,a.Stop,a.Target,slip,slip);
                                bool geometry=a.Side*(bracket.Entry-a.Stop)>0m&&a.Side*(a.Target-bracket.Entry)>0m&&bracket.RiskEur>0m;
                                if(!geometry)throw new InvalidDataException("COMBINED_GEOMETRY_REPLAY");
                                decimal immediate=-NativeExecutableEconomics.EstimateNet(q,q,a.Side,a.Units,bracket.Entry,a.Side>0?q.Bid:q.Ask,slip);
                                foreach(string mode in modes.Where(mode=>mode==modes[1]||a.Units==terms.Contract.MinimumUnits))
                                    rows.Add(new NRow(phase,h,mode,symbol,at,state,f,0m,v.ConservativeMarginEur,bracket.RiskEur,immediate,true,
                                        "CONDITIONAL_SELECTED",null,null,null){ProposedUnits=a.Units,ScenarioCost=cost,VolumeEvidenceIdentity=v.EvidenceIdentity});
                            }
                        }
                    }
                }
                Console.WriteLine("COMBINED_FROZEN_SYMBOL_COMPLETE "+spec.Label+" "+symbol);
            }
            // Match the original selection deduplication semantics exactly.
            var chosen=rows.GroupBy(x=>(x.Model,x.ScenarioCost,x.Symbol,x.H,x.At,x.ProposedUnits,x.Forecast.Geometry.Side,
                Stop:x.State.Anchor-x.Forecast.Geometry.Side*x.Forecast.Geometry.Risk*x.State.Scale,
                Target:x.State.Anchor+x.Forecast.Geometry.Side*x.Forecast.Geometry.Target*x.State.Scale))
                .Select(g=>g.OrderByDescending(x=>x.Forecast.DecisionValue/x.Forecast.ExpectedCapitalHours!.Value)
                    .ThenBy(x=>x.ReservedRisk).ThenBy(x=>x.Forecast.LatestEvidenceAt).First()).ToArray();
            int above=chosen.Count(x=>x.ProposedUnits>input.Markets.Single(m=>m.Market.Name==x.Symbol).Market.DatedDevelopment!.Contract.MinimumUnits);
            if(rows.Count!=old.GetProperty("SelectedRecipeAppearances").GetInt32()||
                chosen.Length!=old.GetProperty("SelectedAlternatives").GetInt32()||
                above!=old.GetProperty("AboveMinimumSelectedAlternatives").GetInt32())
                throw new InvalidDataException("COMBINED_FROZEN_SELECTION_ROSTER");
            var witnesses=XFrozenRows(frozen,"stop-witnesses").Select(j=>j.Deserialize<NativeStopQuoteWitness>(Json)??throw new InvalidDataException("COMBINED_STOP_WITNESS")).ToArray();
            var riskBank=witnesses.GroupBy(w=>(w.Symbol,w.Side)).ToDictionary(g=>g.Key,g=>g.ToArray());
            long fitClock=0;var fitCache=new Dictionary<(string,int,int),NativeStopQuoteSupport?>();
            NativeStopQuoteSupport? Fit(string symbol,int side,int cost,long at)
            {
                if(fitClock!=at){fitCache.Clear();fitClock=at;}
                var key=(symbol,side,cost);
                if(!fitCache.TryGetValue(key,out var fit))fitCache.Add(key,fit=NativeStopQuoteScenarioRisk.Fit(
                    riskBank.GetValueOrDefault((symbol,side))??Array.Empty<NativeStopQuoteWitness>(),spec.SourceSha256,symbol,side,cost,at,true));
                return fit;
            }
            decimal? Held(NativeRemainingMoneyState state,decimal stop,int cost)
            {
                var p=state.Position;var fit=Fit(p.Symbol,p.Side,cost,state.DecisionAt);
                return fit is null?null:NativeStopQuoteScenarioRisk.Project(state with {EvidenceIdentity=spec.SourceSha256},stop,fit,null,null)?.PriceCostDownside;
            }
            decimal? Entry(NRow row,LedgerQuote q,decimal slip,decimal units,decimal stop,int cost)
            {
                int side=row.Forecast.Geometry.Side;
                if(side*((side>0?q.Bid:q.Ask)-stop)<=0m)return null;
                var fit=Fit(row.Symbol,side,cost,q.At);if(fit is null)return null;
                decimal ep=NativeExecutableEconomics.EntryPrice(q,side,slip);
                var p=new LedgerPosition("PROJECTION",row.Symbol,side,units,ep,q.At,0m,q.MarginPerUnit,slip,q,0m);
                var state=new NativeRemainingMoneyState(p,q,q.At,q.At,spec.SourceSha256,units,units);
                var projection=NativeStopQuoteScenarioRisk.Project(state,stop,fit,null,null);
                return projection is null?null:Math.Max(0m,-NativeExecutableEconomics.EstimateNet(q,q,side,units,ep,
                    side>0?q.Bid:q.Ask,q.LiquidationSlippagePerSide??0m)+projection.PriceCostDownside);
            }
            double preparation=watch.Elapsed.TotalSeconds;
            var books=NRunBooks(input,evidence,chosen,local,modes,tape,funding,FactorialFileSha(manifestPath),
                executionControl:true,additionalPriceCostFloor:Entry,registeredStartAt:plan.SelectionFrom,
                additionalHeldPriceCostFloor:Held,combinedSearchWidth:manifest.SearchWidth);
            var report=new{Source=spec.Label,SourceSha256=spec.SourceSha256,ReadScores=readScores,PositiveScores=positiveScores,
                SelectedRecipeAppearances=rows.Count,SelectedAlternatives=chosen.Length,AboveMinimumSelectedAlternatives=above,
                FrozenSelectionRosterMatched=true,FrozenEstimatesReused=true,OriginalLabelsRegenerated=0,
                SourceGeometryReadbackSeconds=preparation,NewBookSeconds=watch.Elapsed.TotalSeconds-preparation,
                OriginalBooks=old.GetProperty("Books").Clone(),Books=books,ConditionalAdditiveValueProxy=true,
                DependenceValueCertified=false,GlobalOptimumCertified=false,AllInRiskCertified=false,CompleteEconomicManagementIntegrated=false};
            reports.Add(report);File.WriteAllBytes(Path.Combine(local,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(report,Json));
        }
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=CombinedFrozenStudy,
            ManifestSha256=FactorialFileSha(manifestPath),Sources=reports,OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,
            OriginalLabelsRegenerated=0,IndependentConfirmation=false,ContinuousDrawdownCertified=false,Orders=0,SourceBrokerRequests=0,CloudActivated=false},Json));
        return 0;
    }
}
