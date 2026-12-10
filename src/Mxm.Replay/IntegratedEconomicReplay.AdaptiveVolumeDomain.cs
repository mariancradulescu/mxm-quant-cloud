using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string AdaptiveDomainStudy="OWNER_NATIVE_ADAPTIVE_VOLUME_DOMAIN_1";
    sealed record VDManifest(SSource[] Sources,string FrozenDirectory,string PreviousBooks,string Study);
    sealed record VDLabel(NativeEconomicAction Action,NativeEconomicActionOutcome? Outcome,string Status,long? RefusedAt,
        bool ConservedOriginalIdentity,bool MonetaryObservationSupported);
    static long? VDRefusal(NativeEconomicAction a,string status,EerEvidence evidence,EerMarket market,long[] clocks)
    {
        if(status!="CONDITIONAL_FILL_GEOMETRY_DECLINED_NO_EXECUTION_LABEL")return null;
        var decision=NCurrent(evidence,market,a.DecisionAt,a.CostScenario,a.Side);if(decision is null)return null;
        int i=Array.BinarySearch(clocks,a.DecisionAt);i=i>=0?i+1:~i;
        for(;i<clocks.Length&&clocks[i]<a.DiagnosticHorizonAt;i++)
            if(NCurrent(evidence,market,clocks[i],a.CostScenario,a.Side) is { } q)
            {
                var b=NativeExecutableEconomics.Bracket(q,a.Side,a.Units,a.Stop,a.Target,
                    decision.LiquidationSlippagePerSide??0m,q.LiquidationSlippagePerSide??0m);
                if(a.Side*(b.Entry-a.Stop)>0m&&a.Side*(a.Target-b.Entry)>0m&&b.RiskEur>0m)return null;
                return clocks[i];
            }
        return null;
    }
    public static int RunAdaptiveVolumeDomain(string manifestPath,string output)
    {
        var manifest=JsonSerializer.Deserialize<VDManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(manifest.Study!=AdaptiveDomainStudy||manifest.Sources.Length!=2)throw new InvalidDataException("VOLUME_DOMAIN_SCOPE");
        Directory.CreateDirectory(output);var reports=new List<object>();
        foreach(var spec in manifest.Sources)
        {
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("VOLUME_DOMAIN_SOURCE");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(spec.Plan),Json)!;
            if(plan.Start!=input.Start||plan.End!=input.End||plan.EvidenceManifestSha256!=input.EvidenceManifestSha256||
                plan.SourceProtocolSha256!=input.ProtocolSha256)throw new InvalidDataException("VOLUME_DOMAIN_PLAN");
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
            var panel=new NativePartialPricePanel(input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)));
            var clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(x=>x).ToArray();
            var frozen=QRead<QTarget>(Path.Combine(manifest.FrozenDirectory,spec.Label),"targets");
            var original=frozen.GroupBy(x=>x.Action.Identity,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
            var counts=new Dictionary<string,long>(StringComparer.Ordinal);void Count(string s)=>counts[s]=counts.GetValueOrDefault(s)+1;
            var rows=new List<NRow>();var riskWitnesses=new HashSet<NativeStopQuoteWitness>();
            var labels=new List<VDLabel>();var scoreReceipts=new List<object>();var usedOriginal=new HashSet<string>();
            long forecastRows=0;
            var modes=new[]{"ADAPTIVE_DOMAIN_MIN_UTILITY_RISK","ADAPTIVE_DOMAIN_VOLUME_UTILITY_RISK"};
            string local=Path.Combine(output,spec.Label);Directory.CreateDirectory(local);
            foreach(var market in input.Markets)
            {
                string symbol=market.Market.Name;
                if(market.Market.DatedDevelopment is not { } terms){Count("TERMS_UNKNOWN");continue;}
                var bars=market.Market.H1.ToDictionary(b=>b.CloseAt);
                var states=market.Market.H1.Select(b=>panel.State(symbol,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();
                var simulator=new XSimulator(input,market,evidence,funding,tape,clocks,spec.SourceSha256);
                foreach(int h in new[]{1,2})
                {
                    var paths=states.Where(s=>s.Origin+h*InfoHour<input.End).Select(s=>JReadPath(panel,bars,s,h)).OfType<JPath>().ToArray();
                    var bank=new Dictionary<string,List<NativeOpportunityObservation>>(StringComparer.Ordinal);
                    foreach(var state in states)
                    {
                        long at=state.Origin+EurOffset;
                        if(at<input.Start||at>=input.End||state.Origin+h*InfoHour>=input.End)continue;
                        var raw=paths.Where(p=>p.AvailableAt+EurOffset<at&&p.State.Origin<state.Origin).TakeLast(168).ToArray();
                        if(raw.Length<24||raw.Select(p=>p.AvailableAt/InfoDay).Distinct().Count()<5){Count("PRICE_SUPPORT_INSUFFICIENT");continue;}
                        var grid=XGrid(JWeights(raw,state,false)).Where(g=>NEligible(market,g.Geometry.Side)).ToArray();
                        bool evaluate=at>=plan.SelectionFrom&&!(at<plan.EvaluationFrom&&state.Origin+h*InfoHour>=plan.EvaluationFrom);
                        string phase=at<plan.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                        foreach(int cost in new[]{0,2})
                        {
                            var q=NCurrent(evidence,market,at,cost);
                            if(q is null){Count("CURRENT_MONEY_UNKNOWN");continue;}
                            foreach(var g in grid)
                            {
                                var volumes=NativeAdaptiveVolumeDomain.Enumerate(terms.Contract,terms.Margin,q,g.Geometry.Side,terms.Digest);
                                if(volumes.Length==0){Count("EXACT_VOLUME_MARGIN_UNKNOWN");continue;}
                                foreach(var v in volumes)
                                {
                                    var a=simulator.Action(state,h,g,cost) with {Units=v.Units};
                                    if(!NativeActionTargets.Valid(a))continue;
                                    Count("DISTINCT_ACTION_RECIPE_APPEARANCES");
                                    if(!bank.TryGetValue(a.ComparableTargetKey,out var history))bank.Add(a.ComparableTargetKey,history=new());
                                    if(evaluate)
                                    {
                                        var estimate=NativePooledOpportunityEconomics.Estimate(history,a);
                                        if(estimate is null)Count("MATURE_MONETARY_SUPPORT_INSUFFICIENT");
                                        else
                                        {
                                            var f=new NForecast(g.Geometry with {ExpectedBars=estimate.MeanHeldHours},
                                                estimate.Gross,estimate.Spread,estimate.Slippage,estimate.Conversion,estimate.Commission,
                                                estimate.SignedFunding,estimate.ConditionalNet,estimate.IntentionDayStandardError,
                                                estimate.MeanLoss,estimate.ObservedWorstLoss,estimate.Identities,estimate.Days,estimate.LatestAvailableAt)
                                            {ExpectedIntentValue=estimate.LowerIntention,ExpectedCapitalHours=estimate.OccupiedMarginEurHours};
                                            decimal slip=q.LiquidationSlippagePerSide??0m;
                                            var bracket=NativeExecutableEconomics.Bracket(q,a.Side,a.Units,a.Stop,a.Target,slip,slip);
                                            bool geometry=a.Side*(bracket.Entry-a.Stop)>0m&&a.Side*(a.Target-bracket.Entry)>0m&&bracket.RiskEur>0m;
                                            decimal immediate=-NativeExecutableEconomics.EstimateNet(q,q,a.Side,a.Units,bracket.Entry,a.Side>0?q.Bid:q.Ask,slip);
                                            bool selected=geometry&&f.DecisionValue>0m&&f.ExpectedCapitalHours>0m;
                                            foreach(string mode in modes.Where(mode=>mode==modes[1]||a.Units==terms.Contract.MinimumUnits))
                                            {
                                                forecastRows++;
                                                if(!selected)continue;
                                                rows.Add(new NRow(phase,h,mode,symbol,at,state,f,0m,v.ConservativeMarginEur,
                                                    geometry?bracket.RiskEur:null,immediate,selected,selected?"CONDITIONAL_SELECTED":"WAIT_OR_INVALID_GEOMETRY",
                                                    null,null,null){ProposedUnits=a.Units,ScenarioCost=cost,VolumeEvidenceIdentity=v.EvidenceIdentity});
                                            }
                                            scoreReceipts.Add(new{a.Identity,a.ComparableTargetKey,a.Symbol,a.Side,a.Origin,a.Units,a.CostScenario,
                                                a.Stop,a.Target,H=h,estimate,Selected=selected,Volume=v});
                                        }
                                    }
                                    // Existing exact labels are reused verbatim. Missing geometries
                                    // or sizes get new conditional labels from the conserved path.
                                    // Later conflicts never change the already-created forecast.
                                    NativeEconomicActionOutcome? y=null;string status;bool reused=false;
                                    if(original.TryGetValue(a.Identity,out var old))
                                    {
                                        if(old.Any(x=>x.Action!=a))throw new InvalidDataException("VOLUME_DOMAIN_ACTION_COLLISION");
                                        reused=true;usedOriginal.Add(a.Identity);
                                        if(old.Any(x=>x.Outcome!=old[0].Outcome||x.Status!=old[0].Status))
                                            status="CONFLICTING_CONSERVED_OUTCOME";
                                        else{y=old[0].Outcome;status=old[0].Status;}
                                        Count("ORIGINAL_IDENTITIES_REUSED");
                                    }
                                    else
                                    {
                                        (y,status)=simulator.Realize(a);Count("ADDITIONAL_CONDITIONAL_LABEL_ATTEMPTS");
                                    }
                                    long? refused=VDRefusal(a,status,evidence,market,clocks);
                                    NativeOpportunityObservation? obs=null;
                                    if(y is {Net:{ },ProtectionPathComplete:true,FundingComplete:true})
                                        obs=new(a,y,y.AvailableAt,false,y.MarginEurHours+v.ConservativeMarginEur*(y.OpenedAt-at)/3600000m);
                                    else if(refused is long refusal)
                                        obs=new(a,null,refusal,true,v.ConservativeMarginEur*(refusal-at)/3600000m);
                                    bool supported=obs is not null&&obs.Valid();
                                    if(supported)
                                    {
                                        history.Add(obs!);Count("SUPPORTED_MONETARY_OBSERVATION");
                                        if(a.Units>terms.Contract.MinimumUnits)Count("SUPPORTED_ABOVE_MINIMUM_OBSERVATION");
                                    }
                                    // Raw quote evidence can mature even when the funding
                                    // component of the conditional label is not known.
                                    if(y is {ProtectionPathComplete:true,ExitReason:"NATIVE_TRADE_STOP_LATER_EXECUTABLE_QUOTE"}&&y.Action==a)
                                    {
                                        var touch=tape.FirstSideThreshold(symbol,a.Side>0,a.Side>0,a.Stop,y.OpenedAt+1,y.CloseRequestedAt);
                                        var entry=NCurrent(evidence,market,y.OpenedAt,cost,a.Side);
                                        var exit=SCurrent(evidence,tape,market,y.ClosedAt,cost,a.Side,out _,heldExit:true)??NCurrent(evidence,market,y.ClosedAt,cost,a.Side,heldExit:true);
                                        if(touch is not null&&touch.At==y.CloseRequestedAt&&touch.CoverageComplete&&!touch.AmbiguousTimestamp&&
                                            entry is not null&&NativeExecutableEconomics.EntryPrice(entry,a.Side,q.LiquidationSlippagePerSide??0m)==y.Entry&&
                                            exit is not null&&NativeExecutableEconomics.ExitPrice(a.Side>0?exit.Bid:exit.Ask,a.Side,exit.LiquidationSlippagePerSide??0m)==y.Exit)
                                        {
                                            var w=new NativeStopQuoteWitness(spec.SourceSha256,symbol,a.Side,cost,touch.At,y.ClosedAt,a.Stop,
                                                q.Bid,q.Ask,exit.Bid,exit.Ask,q.LiquidationSlippagePerSide??0m,exit.LiquidationSlippagePerSide??0m,true,true);
                                            if(NativeStopQuoteScenarioRisk.ModelWitness(w))riskWitnesses.Add(w);
                                        }
                                    }
                                    Count("LABEL/"+status);
                                    labels.Add(new(a,y,status,refused,reused,supported));
                                }
                            }
                        }
                    }
                }
                // Shard and release labels for each symbol to bound retained memory.
                string symbolDir=Path.Combine(local,"symbols",NativeActionTargets.Hash(symbol));
                XWriteShards(symbolDir,"domain",labels);
                XWriteShards(symbolDir,"scores",scoreReceipts);
                labels.Clear();scoreReceipts.Clear();
                Console.WriteLine("VOLUME_DOMAIN_SYMBOL_COMPLETE "+spec.Label+" "+symbol);
            }
            XWriteShards(local,"stop-witnesses",riskWitnesses);
            var riskBank=riskWitnesses.GroupBy(w=>(w.Symbol,w.Side)).ToDictionary(g=>g.Key,g=>g.ToArray());
            // All price/cost floors are optional additional conditional evidence;
            // the prior reserve and complete funding checks remain binding.
            long fitClock=0;
            var fitCache=new Dictionary<(string,int,int),NativeStopQuoteSupport?>();
            NativeStopQuoteSupport? Fit(string symbol,int side,int cost,long at)
            {
                if(fitClock!=at){fitCache.Clear();fitClock=at;}
                var key=(symbol,side,cost);
                if(!fitCache.TryGetValue(key,out var fit))
                    fitCache.Add(key,fit=NativeStopQuoteScenarioRisk.Fit(riskBank.GetValueOrDefault((symbol,side))??Array.Empty<NativeStopQuoteWitness>(),
                        spec.SourceSha256,symbol,side,cost,at,true));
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
            // All positively valued alternatives compete at the actual common
            // portfolio clock; a rejected larger size cannot suppress a smaller
            // financeable one. No artificial size increase for REDUCE.
            var selectedRows=rows.Where(x=>x.Selected).GroupBy(x=>(x.Model,x.ScenarioCost,x.Symbol,x.H,x.At,x.ProposedUnits,
                x.Forecast.Geometry.Side,Stop:x.State.Anchor-x.Forecast.Geometry.Side*x.Forecast.Geometry.Risk*x.State.Scale,
                Target:x.State.Anchor+x.Forecast.Geometry.Side*x.Forecast.Geometry.Target*x.State.Scale))
                .Select(g=>g.OrderByDescending(x=>x.Forecast.DecisionValue/x.Forecast.ExpectedCapitalHours!.Value)
                    .ThenBy(x=>x.ReservedRisk).ThenBy(x=>x.Forecast.LatestEvidenceAt).First()).ToArray();
            var books=NRunBooks(input,evidence,selectedRows,local,modes,tape,funding,FactorialFileSha(manifestPath),
                executionControl:true,additionalPriceCostFloor:Entry,registeredStartAt:plan.SelectionFrom,
                additionalHeldPriceCostFloor:Held);
            var report=new{Source=spec.Label,SourceSha256=spec.SourceSha256,ConservedAppearances=frozen.Length,
                ConservedIdentities=original.Count,ReusedOriginalIdentities=usedOriginal.Count,Counts=counts,
                ForecastRows=forecastRows,SelectedRecipeAppearances=rows.Count,SelectedAlternatives=selectedRows.Length,
                LiteralDuplicateAllocationAlternativesRemoved=rows.Count-selectedRows.Length,
                AboveMinimumSelectedAlternatives=selectedRows.Count(x=>x.ProposedUnits>input.Markets.Single(m=>m.Market.Name==x.Symbol).Market.DatedDevelopment!.Contract.MinimumUnits),
                DistinctStopEvents=riskWitnesses.Select(w=>(w.Symbol,w.Side,w.TriggerAt)).Distinct().Count(),
                Books=books,AllInRiskCertified=false,CompleteEconomicManagementIntegrated=false,FullUniverseCertified=false};
            reports.Add(report);File.WriteAllBytes(Path.Combine(local,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(report,Json));
        }
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=AdaptiveDomainStudy,
            ManifestSha256=FactorialFileSha(manifestPath),Sources=reports,OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,
            ExactConservedLabelsReused=true,NewConditionalLabelsGenerated=true,IndependentConfirmation=false,
            ContinuousDrawdownCertified=false,Orders=0,SourceBrokerRequests=0,CloudActivated=false},Json));return 0;
    }
}
