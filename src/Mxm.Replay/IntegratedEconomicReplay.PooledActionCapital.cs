using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string PooledCapitalStudy="OWNER_NATIVE_POOLED_ACTION_CAPITAL_1";
    const string GeometryCapitalStudy="OWNER_NATIVE_GEOMETRY_POOL_CAPITAL_1";
    const string ContextCapitalStudy="OWNER_NATIVE_CONTEXT_POOL_CAPITAL_1";
    const string ContextPeakCapitalStudy="OWNER_NATIVE_CONTEXT_PEAK_BOUND_CAPITAL_1";
    const string ContextRecoveredFxStudy="OWNER_NATIVE_CONTEXT_RECOVERED_FX_CAPITAL_1";
    sealed record PCFxComponent(string Symbol,string Side,long Raw,long ObservedAt);
    sealed record PCFxClock(long At,PCFxComponent[] Components,bool HistoricalBrokerConversionCertified);
    sealed record PCFxWitness(string Study,string RunId,string CaptureRun,string SourceSha256,long CaptureArtifact,
        string CaptureArchiveSHA256,PCFxClock[] Clocks,bool HistoricalBrokerConversionCertified,int Orders,bool CloudActivated);
    static IReadOnlyDictionary<(string Asset,long At),NativeOriginalFxRate> PCReadRecoveredFx(string path,string digest,string source)
    {
        if(FactorialFileSha(path)!=digest)throw new InvalidDataException("RECOVERED_FX_WITNESS_HASH");
        var w=JsonSerializer.Deserialize<PCFxWitness>(File.ReadAllBytes(path),Json)!;
        long[] clocks={1794249413177L,1794251761455L,1794251761656L,1794251762058L};
        if(w.Study!="OWNER_HELD_FX_BRIDGE_RECOVERY_1"||w.RunId!="48780087498"||w.CaptureRun!="48777995800"||
            w.SourceSha256!=source||w.CaptureArtifact!=16519649731||
            w.CaptureArchiveSHA256!="55ea39142c1cce4de4795d25190077f394468fb099dd6ac1b678ce38095e29a4"||
            w.HistoricalBrokerConversionCertified||w.Orders!=0||w.CloudActivated||
            !w.Clocks.Select(x=>x.At).SequenceEqual(clocks))
            throw new InvalidDataException("RECOVERED_FX_WITNESS_SCOPE");
        var result=new Dictionary<(string Asset,long At),NativeOriginalFxRate>();
        foreach(var c in w.Clocks)
        {
            if(c.HistoricalBrokerConversionCertified||c.Components.Length!=4||c.Components.Any(x=>x.Raw<=0||x.ObservedAt<=0||
                x.ObservedAt>c.At||c.At-x.ObservedAt>30000L))throw new InvalidDataException("RECOVERED_FX_COMPONENT");
            var p=c.Components.ToDictionary(x=>(x.Symbol,x.Side),x=>x.Raw);
            if(!p.TryGetValue(("USDJPY","BID"),out long ub)||!p.TryGetValue(("USDJPY","ASK"),out long ua)||
                !p.TryGetValue(("EURJPY","BID"),out long eb)||!p.TryGetValue(("EURJPY","ASK"),out long ea)||ub>ua||eb>ea)
                throw new InvalidDataException("RECOVERED_FX_PAIR");
            var rate=new NativeOriginalFxRate((decimal)ub/ea,(decimal)ua/eb,new[]{"USDJPY","EURJPY"});
            if(rate.CreditToEur<=0m||rate.DebitToEur<rate.CreditToEur)throw new InvalidDataException("RECOVERED_FX_DIRECTION");
            result.Add(("USD",c.At),rate);
        }
        return result;
    }
    public static int RecoveredFxPointProof()
    {
        long[] clocks={1794249413177L,1794251761455L,1794251761656L,1794251762058L};
        PCFxComponent[] Components(long at)=>new[]{
            new PCFxComponent("USDJPY","BID",15000000L,at-30000),
            new PCFxComponent("USDJPY","ASK",15002000L,at-1),
            new PCFxComponent("EURJPY","BID",16000000L,at-1),
            new PCFxComponent("EURJPY","ASK",16002000L,at-1)};
        var w=new PCFxWitness("OWNER_HELD_FX_BRIDGE_RECOVERY_1","48780087498","48777995800","synthetic",16519649731,
            "55ea39142c1cce4de4795d25190077f394468fb099dd6ac1b678ce38095e29a4",
            clocks.Select(x=>new PCFxClock(x,Components(x),false)).ToArray(),false,0,false);
        string file=Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file,JsonSerializer.SerializeToUtf8Bytes(w,Json));
            var rates=PCReadRecoveredFx(file,FactorialFileSha(file),"synthetic");
            if(rates.Count!=4||rates[("USD",clocks[0])].CreditToEur!=15000000m/16002000m||
                rates[("USD",clocks[0])].DebitToEur!=15002000m/16000000m||
                rates.ContainsKey(("USD",clocks[0]+1))||rates.ContainsKey(("JPY",clocks[0])))
                throw new InvalidDataException("RECOVERED_FX_PROOF_DIRECTION");
            foreach(long invalid in new[]{clocks[0]-30001,clocks[0]+1})
            {
                var components=Components(clocks[0]);components[0]=components[0] with {ObservedAt=invalid};
                var bad=w with {Clocks=new[]{new PCFxClock(clocks[0],components,false)}.Concat(w.Clocks.Skip(1)).ToArray()};
                File.WriteAllBytes(file,JsonSerializer.SerializeToUtf8Bytes(bad,Json));
                bool rejected=false;try{PCReadRecoveredFx(file,FactorialFileSha(file),"synthetic");}
                catch(InvalidDataException){rejected=true;}
                if(!rejected)throw new InvalidDataException("RECOVERED_FX_PROOF_FRESHNESS");
            }
        }
        finally{File.Delete(file);}
        Console.WriteLine("RECOVERED_FX_EXACT_POINT_DIRECTION_AND_NEGATIVE_PROOF_OK");return 0;
    }
    sealed record PCManifest(SSource[] Sources,string FrozenDirectory,string PreviousBooks,string Study,string? ReadbackDirectory=null,
        string? GeometryComparisonDirectory=null,string? ContextComparisonDirectory=null,
        string? RecoveredFxWitness=null,string? RecoveredFxSha256=null,string? FxComparisonDirectory=null);
    sealed record PCSavedContextScore(string Mode,string Identity,string Symbol,int Side,long DecisionAt,int H,
        NativePooledOpportunityEstimate estimate,bool Selected);
    static int? PCRegime(NativePartialPriceState? state,int side)
    {
        if(state is null||state.Features[0] is not decimal trend)return null;
        int range=state.Features[4] is decimal expansion?Math.Sign(expansion)+1:3;
        return (Math.Sign(side*trend)+1)*4+range;
    }
    sealed record PCReadback(string Identity,string Target,string Symbol,int Side,long Origin,long DecisionAt,int Appearances,
        bool SelectedByAnyOriginalModel,string Status,long? AvailableAt,decimal? ConditionalNet,decimal? ConditionalGross,
        bool? ModeledRefusal,decimal? ConditionalOccupancy);
    sealed record PCRefusal(string Model,string Symbol,int H,long At,long AvailableAt,string ActionIdentity,string Reason,decimal ExecutionCashNet);
    sealed record PCItem(XScored Forecast,QTarget Target);
    sealed record PCCandidate(NativeEconomicAction Action,PCItem Representative,bool SelectedByAnyOriginalModel,
        decimal OriginalWorstLoss,NativeOpportunityObservation? Observation,string EvidenceStatus);
    static bool PCEqual(NativeEconomicActionOutcome x,NativeEconomicActionOutcome y)=>
        x.Action==y.Action&&x.OpenedAt==y.OpenedAt&&x.ClosedAt==y.ClosedAt&&x.CloseRequestedAt==y.CloseRequestedAt&&
        x.AvailableAt==y.AvailableAt&&x.Entry==y.Entry&&x.Exit==y.Exit&&x.Gross==y.Gross&&x.Spread==y.Spread&&
        x.Slippage==y.Slippage&&x.Conversion==y.Conversion&&x.Commission==y.Commission&&x.SignedFunding==y.SignedFunding&&x.Net==y.Net;
    public static int RunPooledActionCapital(string manifestPath,string output)
    {
        var manifest=JsonSerializer.Deserialize<PCManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(manifest.Study=="OWNER_NATIVE_RECOVERED_FX_POINT_PROOF_1")
        {
            if(manifest.Sources.Length!=0||manifest.FrozenDirectory!=""||manifest.PreviousBooks!=""||
                manifest.ReadbackDirectory is not null||manifest.GeometryComparisonDirectory is not null||
                manifest.ContextComparisonDirectory is not null||manifest.RecoveredFxWitness is not null||
                manifest.RecoveredFxSha256 is not null||manifest.FxComparisonDirectory is not null)
                throw new InvalidDataException("RECOVERED_FX_PROOF_SCOPE");
            return RecoveredFxPointProof();
        }
        bool recoveredFx=manifest.Study==ContextRecoveredFxStudy;
        bool conditionalPeak=manifest.Study==ContextPeakCapitalStudy||recoveredFx;
        bool contextTransfer=manifest.Study==ContextCapitalStudy||conditionalPeak;
        bool geometryTransfer=manifest.Study==GeometryCapitalStudy||contextTransfer;
        if((!geometryTransfer&&manifest.Study!=PooledCapitalStudy)||manifest.Sources.Length!=(recoveredFx?1:2)||
            recoveredFx!=!string.IsNullOrWhiteSpace(manifest.RecoveredFxWitness)||
            recoveredFx!=!string.IsNullOrWhiteSpace(manifest.RecoveredFxSha256)||
            recoveredFx!=!string.IsNullOrWhiteSpace(manifest.FxComparisonDirectory)||
            (recoveredFx&&manifest.Sources[0].Label!="CURRENT_EXPOSED")||
            geometryTransfer!=!string.IsNullOrWhiteSpace(manifest.ReadbackDirectory)||
            contextTransfer!=!string.IsNullOrWhiteSpace(manifest.GeometryComparisonDirectory)||
            conditionalPeak!=!string.IsNullOrWhiteSpace(manifest.ContextComparisonDirectory))
            throw new InvalidDataException("POOLED_CAPITAL_SCOPE");
        Directory.CreateDirectory(output);var reports=new List<object>();
        foreach(var spec in manifest.Sources)
        {
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("POOLED_CAPITAL_SOURCE");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
            var panel=new NativePartialPricePanel(input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)),
                contextTransfer?NativePriceFeatureAvailability.HistoricalCoupledV1:NativePriceFeatureAvailability.IndependentV2);
            var markets=input.Markets.ToDictionary(x=>x.Market.Name,StringComparer.Ordinal);
            var frozen=Path.Combine(manifest.FrozenDirectory,spec.Label);
            var previous=Path.Combine(manifest.PreviousBooks,spec.Label);
            var targets=QRead<QTarget>(frozen,"targets").ToDictionary(x=>(x.Model,x.Symbol,x.H,x.At));
            var forecasts=QRead<XScored>(frozen,"forecasts");
            var refusals=QRead<PCRefusal>(previous,"supported-refusals").ToDictionary(x=>(x.Model,x.Symbol,x.H,x.At));
            if(forecasts.Length!=targets.Count)throw new InvalidDataException("POOLED_CAPITAL_POPULATION");
            var joined=forecasts.Select(f=>
            {
                var t=targets[(f.Model,f.Symbol,f.H,f.At)];
                if(f.Source!=spec.Label||t.Action.SourceIdentity!=spec.SourceSha256||t.Action.DecisionAt!=f.At||
                    t.Action.ComparableTargetKey!=f.Forecast.TargetKey||f.Forecast.LatestAvailableAt>=f.At||
                    t.Action.Side!=f.Side||t.Outcome is { } y&&(y.Action!=t.Action||y.Identity!=t.Action.Identity))
                    throw new InvalidDataException("POOLED_CAPITAL_IDENTITY");
                return new PCItem(f,t);
            }).ToArray();
            var counts=new Dictionary<string,int>(StringComparer.Ordinal);void Count(string s)=>counts[s]=counts.GetValueOrDefault(s)+1;
            var candidates=new List<PCCandidate>();var witnesses=new List<NativeStopQuoteWitness>();
            var identityReceipts=new List<object>();
            string? readbackRoot=geometryTransfer?Path.Combine(manifest.ReadbackDirectory!,spec.Label):null;
            var saved=readbackRoot is null?null:QRead<PCReadback>(readbackRoot,"identities").ToDictionary(x=>x.Identity,StringComparer.Ordinal);
            if(readbackRoot is not null)
            {
                using var summary=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(readbackRoot,"summary.json")));
                var sr=summary.RootElement;
                if(sr.GetProperty("SourceSha256").GetString()!=spec.SourceSha256||
                    sr.GetProperty("Appearances").GetInt32()!=forecasts.Length||
                    sr.GetProperty("DistinctIdentities").GetInt32()!=saved!.Count)
                    throw new InvalidDataException("GEOMETRY_CAPITAL_READBACK_SOURCE");
                witnesses.AddRange(QRead<NativeStopQuoteWitness>(readbackRoot,"stop-quote-witnesses"));
                if(witnesses.Count!=sr.GetProperty("RiskWitnesses").GetInt32()||
                    witnesses.Any(w=>!NativeStopQuoteScenarioRisk.ModelWitness(w)))
                    throw new InvalidDataException("GEOMETRY_CAPITAL_READBACK_WITNESSES");
            }
            foreach(var group in joined.GroupBy(x=>x.Target.Action.Identity,StringComparer.Ordinal))
            {
                var items=group.OrderBy(x=>x.Forecast.Model,StringComparer.Ordinal).ToArray();
                var item=items[0];var a=item.Target.Action;var y=item.Target.Outcome;var market=markets[a.Symbol];
                // Identity collision is a structural error. Conflicting later outcomes
                // invalidate feedback ONLY; they never suppress the current candidate.
                if(items.Any(x=>x.Target.Action!=a))throw new InvalidDataException("POOLED_CAPITAL_ACTION_COLLISION");
                bool conflicting=items.Any(x=>x.Target.Outcome!=y||x.Target.Status!=item.Target.Status);
                NativeOpportunityObservation? obs=null;string status=conflicting?"CONFLICTING_LATER_OUTCOME":"OUTCOME_UNSUPPORTED";
                if(saved is not null)
                {
                    if(!saved.Remove(a.Identity,out var receipt)||receipt.Target!=a.ComparableTargetKey||
                        receipt.Symbol!=a.Symbol||receipt.Side!=a.Side||receipt.Origin!=a.Origin||receipt.DecisionAt!=a.DecisionAt||
                        receipt.Appearances!=items.Length||receipt.SelectedByAnyOriginalModel!=items.Any(z=>z.Forecast.Selected))
                        throw new InvalidDataException("GEOMETRY_CAPITAL_READBACK_IDENTITY");
                    status=receipt.Status;
                    if(status=="EXACT_SOURCE_EXECUTION_AND_FUNDING_READBACK")
                    {
                        if(conflicting||y is null||receipt.AvailableAt!=y.AvailableAt||receipt.ConditionalNet!=y.Net||
                            receipt.ConditionalGross!=y.Gross||receipt.ModeledRefusal!=false||
                            receipt.ConditionalOccupancy is not decimal occupied)
                            throw new InvalidDataException("GEOMETRY_CAPITAL_READBACK_EXECUTION");
                        obs=new(a,y,y.AvailableAt,false,occupied);
                    }
                    else if(status=="CONSERVED_SUPPORTED_REFUSAL")
                    {
                        var rr=items.Select(x=>refusals.GetValueOrDefault((x.Forecast.Model,x.Forecast.Symbol,x.Forecast.H,x.Forecast.At)))
                            .OfType<PCRefusal>().ToArray();
                        if(conflicting||item.Target.Status!="CONDITIONAL_FILL_GEOMETRY_DECLINED_NO_EXECUTION_LABEL"||
                            receipt.AvailableAt is not long refusalAt||receipt.ModeledRefusal!=true||
                            receipt.ConditionalNet.HasValue||receipt.ConditionalGross.HasValue||
                            receipt.ConditionalOccupancy is not decimal occupied||rr.Length==0||
                            rr.Any(z=>z.ActionIdentity!=a.Identity||z.Reason!=item.Target.Status||z.ExecutionCashNet!=0m||z.AvailableAt!=refusalAt))
                            throw new InvalidDataException("GEOMETRY_CAPITAL_READBACK_REFUSAL");
                        obs=new(a,null,refusalAt,true,occupied);
                    }
                    else if(receipt.AvailableAt.HasValue||receipt.ModeledRefusal.HasValue||
                        receipt.ConditionalNet.HasValue||receipt.ConditionalGross.HasValue||receipt.ConditionalOccupancy.HasValue)
                        throw new InvalidDataException("GEOMETRY_CAPITAL_UNKNOWN_NOT_ZERO");
                    if(obs is not null&&!obs.Valid())throw new InvalidDataException("GEOMETRY_CAPITAL_READBACK_MONEY");
                }
                else
                {
                var decision=NCurrent(evidence,market,a.DecisionAt,2,a.Side);
                if(decision is null)throw new InvalidDataException("POOLED_CAPITAL_DECISION_MARK");
                if(!conflicting&&y is {Net:{ },ProtectionPathComplete:true,FundingComplete:true})
                {
                    var entry=NCurrent(evidence,market,y.OpenedAt,2,a.Side);
                    var raw=y.ExitReason=="NATIVE_TRADE_STOP_LATER_EXECUTABLE_QUOTE"?
                        SCurrent(evidence,tape,market,y.ClosedAt,2,a.Side,out _,heldExit:true):null;
                    var grid=NCurrent(evidence,market,y.ClosedAt,2,a.Side,heldExit:true);
                    var coverage=tape.ActionSideCoverage(a.Symbol,a.Side,y.OpenedAt+1,
                        y.ExitReason=="NATIVE_TRADE_STOP_LATER_EXECUTABLE_QUOTE"?y.CloseRequestedAt:y.ClosedAt);
                    LedgerQuote? match=null;
                    if(entry is not null&&coverage)
                    {
                        var terms=market.Market.DatedDevelopment!;
                        decimal? signed=Financing(terms,y.OpenedAt,y.ClosedAt,a.Side,a.Units,
                            t=>funding.Charge(a.Symbol,terms.Contract.QuoteAsset,t),y.OpenedAt);
                        if(signed<0m)signed*=1m+a.CostScenario/2m;
                        if(signed==y.SignedFunding)
                            foreach(var q in new[]{raw,grid}.OfType<LedgerQuote>())
                            {
                                var readback=NativeActionTargets.Settle(a,entry,q,decision.LiquidationSlippagePerSide??0m,
                                    q.LiquidationSlippagePerSide??0m,y.CloseRequestedAt,y.ExitReason,signed,y.AvailableAt,coverage,y.MarginEurHours);
                                if(PCEqual(y,readback)){match=q;break;}
                            }
                    }
                    if(match is not null)
                    {
                        obs=new(a,y,y.AvailableAt,false,y.MarginEurHours+decision.MarginPerUnit*a.Units*(y.OpenedAt-a.DecisionAt)/3600000m);
                        if(!obs.Valid())throw new InvalidDataException("POOLED_CAPITAL_MONETARY_IDENTITY");
                        status="EXACT_SOURCE_EXECUTION_AND_FUNDING_READBACK";
                        if(y.ExitReason=="NATIVE_TRADE_STOP_LATER_EXECUTABLE_QUOTE")
                        {
                            var touch=tape.FirstSideThreshold(a.Symbol,a.Side>0,a.Side>0,a.Stop,y.OpenedAt+1,y.CloseRequestedAt);
                            if(touch is not null&&touch.At==y.CloseRequestedAt&&touch.CoverageComplete&&!touch.AmbiguousTimestamp)
                            {
                                var w=new NativeStopQuoteWitness(spec.SourceSha256,a.Symbol,a.Side,a.CostScenario,touch.At,y.ClosedAt,a.Stop,
                                    decision.Bid,decision.Ask,match.Bid,match.Ask,decision.LiquidationSlippagePerSide??0m,
                                    match.LiquidationSlippagePerSide??0m,true,true);
                                if(NativeStopQuoteScenarioRisk.ModelWitness(w))witnesses.Add(w);
                            }
                        }
                    }
                    else status="SOURCE_MONETARY_READBACK_UNRESOLVED";
                }
                else if(!conflicting&&item.Target.Status=="CONDITIONAL_FILL_GEOMETRY_DECLINED_NO_EXECUTION_LABEL")
                {
                    var rr=items.Select(x=>refusals.GetValueOrDefault((x.Forecast.Model,x.Forecast.Symbol,x.Forecast.H,x.Forecast.At))).ToArray();
                    var known=rr.OfType<PCRefusal>().ToArray();
                    if(known.Length>0&&known.All(z=>z.ActionIdentity==a.Identity&&z.Reason==item.Target.Status&&
                        z.ExecutionCashNet==0m&&z.AvailableAt==known[0].AvailableAt))
                    {
                        long at=known[0].AvailableAt;
                        obs=new(a,null,at,true,decision.MarginPerUnit*a.Units*(at-a.DecisionAt)/3600000m);
                        if(!obs.Valid())throw new InvalidDataException("POOLED_CAPITAL_REFUSAL_IDENTITY");
                        status="CONSERVED_SUPPORTED_REFUSAL";
                    }
                }
                }
                Count(status);
                candidates.Add(new(a,item,items.Any(z=>z.Forecast.Selected),items.Max(z=>z.Forecast.Forecast.ObservedWorstLoss),obs,status));
                identityReceipts.Add(new{Identity=a.Identity,Target=a.ComparableTargetKey,a.Symbol,a.Side,a.Origin,a.DecisionAt,
                    Appearances=items.Length,SelectedByAnyOriginalModel=items.Any(z=>z.Forecast.Selected),Status=status,
                    AvailableAt=obs?.AvailableAt,ConditionalNet=obs?.Outcome?.Net,ConditionalGross=obs?.Outcome?.Gross,
                    ModeledRefusal=obs?.SupportedRefusal,ConditionalOccupancy=obs?.OccupiedMarginEurHours});
            }
            if(saved is not null&&saved.Count!=0)throw new InvalidDataException("GEOMETRY_CAPITAL_READBACK_ROSTER");
            string local=Path.Combine(output,spec.Label);Directory.CreateDirectory(local);
            // The new study binds the immutable prior receipts rather than
            // regenerating or copying their large identity and stop-witness shards.
            if(!geometryTransfer)
            {
                XWriteShards(local,"identities",identityReceipts);
                XWriteShards(local,"stop-quote-witnesses",witnesses);
            }
            var bank=candidates.Where(x=>x.Observation is not null).GroupBy(x=>geometryTransfer?
                NativePooledOpportunityEconomics.GeometryPoolKey(x.Action):x.Action.ComparableTargetKey)
                .ToDictionary(g=>g.Key,g=>g.ToArray());
            var riskBank=witnesses.GroupBy(w=>(w.Symbol,w.Side)).ToDictionary(g=>g.Key,g=>g.ToArray());
            var riskCounts=new Dictionary<string,int>(StringComparer.Ordinal);
            decimal? RiskFloor(NRow row,LedgerQuote q,decimal plannedSlip,decimal units,decimal stop,int cost)
            {
                int side=row.Forecast.Geometry.Side;
                var fit=NativeStopQuoteScenarioRisk.Fit(riskBank.GetValueOrDefault((row.Symbol,side))??Array.Empty<NativeStopQuoteWitness>(),
                    spec.SourceSha256,row.Symbol,side,cost,q.At,true);
                decimal? floor=null;
                if(fit is not null&&side*((side>0?q.Bid:q.Ask)-stop)>0m)
                {
                    decimal ep=NativeExecutableEconomics.EntryPrice(q,side,plannedSlip);
                    var p=new LedgerPosition("PROJECTION",row.Symbol,side,units,ep,q.At,0m,q.MarginPerUnit,plannedSlip,q,0m);
                    var state=new NativeRemainingMoneyState(p,q,q.At,q.At,spec.SourceSha256,units,units);
                    var projection=NativeStopQuoteScenarioRisk.Project(state,stop,fit,null,null);
                    if(projection is not null)
                    {
                        decimal immediate=-NativeExecutableEconomics.EstimateNet(q,q,side,units,ep,side>0?q.Bid:q.Ask,q.LiquidationSlippagePerSide??0m);
                        floor=Math.Max(0m,immediate+projection.PriceCostDownside);
                    }
                }
                string key=row.Model+"/S"+cost+"/"+row.Symbol+(floor.HasValue?"/PRICE_COST_FLOOR_SUPPORTED":"/PRICE_COST_FLOOR_UNKNOWN");
                riskCounts[key]=riskCounts.GetValueOrDefault(key)+1;
                return floor; // never a full funding/FX/gap guarantee
            }
            var paths=new Dictionary<(string,int),JPath[]>();
            foreach(var market in input.Markets)
            {
                var bars=market.Market.H1.ToDictionary(b=>b.CloseAt);
                var states=market.Market.H1.Select(b=>panel.State(market.Market.Name,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();
                foreach(int h in new[]{1,2})paths[(market.Market.Name,h)]=states.Where(x=>x.Origin+h*InfoHour<input.End)
                    .Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
            }
            var modes=contextTransfer?new[]{"CONTEXT_EXPANDING_FLAT_UTILITY_RISK","CONTEXT_EXPANDING_REGIME_UTILITY_RISK"}:
                geometryTransfer?new[]{"GEOMETRY_FLAT_UTILITY_RISK","GEOMETRY_KERNEL_UTILITY_RISK"}:
                new[]{"POOLED_ALL_UTILITY_RISK","POOLED_SELECTED_UTILITY_RISK"};
            var regimes=contextTransfer?candidates.ToDictionary(x=>x.Action.Identity,
                x=>PCRegime(panel.State(x.Action.Symbol,x.Action.Origin,x.Action.DecisionAt),x.Action.Side),StringComparer.Ordinal):null;
            int? Regime(NativeEconomicAction x)=>regimes?.GetValueOrDefault(x.Identity);
            // Within a UTC day all matured prior-day labels are identical for
            // this pool and regime. Cache only that invariant distribution;
            // current identity and decision clock are rebound on read.
            var contextCache=new Dictionary<(string Pool,long Day,int? Regime,string Mode),NativePooledOpportunityEstimate?>();
            var rows=new List<NRow>();var scoreReceipts=new List<object>();
            var savedContext=conditionalPeak?QRead<PCSavedContextScore>(Path.Combine(manifest.ContextComparisonDirectory!,spec.Label),"scores")
                .ToDictionary(s=>(s.Mode,s.Identity)):null;
            int matchedContextScores=0;
            foreach(var candidate in candidates.OrderBy(x=>x.Action.DecisionAt).ThenBy(x=>x.Action.Identity,StringComparer.Ordinal))
            {
                var a=candidate.Action;var f=candidate.Representative.Forecast;var market=markets[a.Symbol];
                var state=panel.State(a.Symbol,a.Origin,a.DecisionAt)??throw new InvalidDataException("POOLED_CAPITAL_STATE");
                if(a.Stop!=state.Anchor-f.Side*f.Risk*state.Scale||a.Target!=state.Anchor+f.Side*f.Target*state.Scale)
                    throw new InvalidDataException("POOLED_CAPITAL_GEOMETRY");
                var past=paths[(a.Symbol,f.H)].Where(p=>p.AvailableAt+EurOffset<a.DecisionAt&&p.State.Origin<a.Origin).TakeLast(168).ToArray();
                var g=JEstimate(JWeights(past,state,false),f.Side,f.Target,f.Risk);
                if(geometryTransfer&&a.Units!=market.Market.DatedDevelopment!.Contract.MinimumUnits)
                    throw new InvalidDataException("GEOMETRY_CAPITAL_FROZEN_UNITS");
                var available=bank.GetValueOrDefault(geometryTransfer?NativePooledOpportunityEconomics.GeometryPoolKey(a):
                    a.ComparableTargetKey)??Array.Empty<PCCandidate>();
                foreach(string mode in modes)
                {
                    var eligible=available.Where(x=>geometryTransfer||mode==modes[0]||x.SelectedByAnyOriginalModel).Select(x=>x.Observation!);
                    NativePooledOpportunityEstimate? estimate;
                    if(contextTransfer)
                    {
                        var key=(NativePooledOpportunityEconomics.GeometryPoolKey(a),a.DecisionAt/86400000L,
                            mode==modes[1]?Regime(a):null,mode);
                        if(!contextCache.TryGetValue(key,out var cached))
                        {
                            cached=NativePooledOpportunityEconomics.EstimateContext(eligible,a,Regime,mode==modes[1]);
                            contextCache.Add(key,cached);
                        }
                        estimate=cached is null?null:cached with {TargetKey=a.ComparableTargetKey,At=a.DecisionAt};
                    }
                    else estimate=geometryTransfer?NativePooledOpportunityEconomics.EstimateGeometry(eligible,a,mode==modes[1]):
                        NativePooledOpportunityEconomics.Estimate(eligible,a);
                    if(estimate is null){Count(mode+"/INSUFFICIENT_SUPPORT");continue;}
                    var n=new NForecast(g with {ExpectedBars=estimate.MeanHeldHours},estimate.Gross,estimate.Spread,estimate.Slippage,
                        estimate.Conversion,estimate.Commission,estimate.SignedFunding,estimate.ConditionalNet,estimate.IntentionDayStandardError,
                        estimate.MeanLoss,Math.Max(candidate.OriginalWorstLoss,estimate.ObservedWorstLoss),
                        estimate.Identities,estimate.Days,Math.Max(f.Forecast.LatestAvailableAt,estimate.LatestAvailableAt))
                    {
                        ExpectedIntentValue=estimate.LowerIntention,ExpectedCapitalHours=estimate.OccupiedMarginEurHours
                    };
                    var row=TRow(evidence,market,state,f.H,f.Phase,mode,n,0m,null,null);
                    if(savedContext is not null)
                    {
                        if(!savedContext.Remove((mode,a.Identity),out var savedScore)||savedScore.Symbol!=a.Symbol||
                            savedScore.Side!=a.Side||savedScore.DecisionAt!=a.DecisionAt||savedScore.H!=f.H||
                            savedScore.Selected!=row.Selected||NativeActionTargets.Hash(savedScore.estimate)!=NativeActionTargets.Hash(estimate))
                            throw new InvalidDataException("CONTEXT_PEAK_FROZEN_FORECAST_EXACT_PARITY");
                        matchedContextScores++;
                    }
                    rows.Add(row);
                    scoreReceipts.Add(new{Mode=mode,Identity=a.Identity,a.Symbol,a.Side,a.DecisionAt,f.H,
                        estimate,OriginalSelected=candidate.SelectedByAnyOriginalModel,Selected=row.Selected,
                        Actual=candidate.Observation?.Outcome?.Net,ActualGross=candidate.Observation?.Outcome?.Gross,
                        ActualAvailableAt=candidate.Observation?.AvailableAt,SupportedRefusal=candidate.Observation?.SupportedRefusal});
                }
            }
            XWriteShards(local,"scores",scoreReceipts);
            if(savedContext is {Count:>0})throw new InvalidDataException("CONTEXT_PEAK_FROZEN_FORECAST_ROSTER");
            // The common book accepts one geometry per symbol/horizon/clock;
            // alternative geometries remain in scores, not duplicate capital.
            var chosen=rows.Where(x=>x.Selected).GroupBy(x=>(x.Model,x.Symbol,x.At,x.H))
                .Select(g=>g.OrderByDescending(x=>x.Forecast.DecisionValue/x.Forecast.ExpectedCapitalHours!.Value)
                    .ThenBy(x=>x.ReservedRisk).ThenBy(x=>x.Forecast.Geometry.Side).ThenBy(x=>x.Forecast.Geometry.Risk)
                    .ThenBy(x=>x.Forecast.Geometry.Target).First()).ToArray();
            var selectedModes=modes.Where(mode=>chosen.Any(x=>x.Model==mode)).ToArray();
            // Freeze all pre-book scores, geometry and selection before the new monetary authority is enabled.
            if(recoveredFx)
            {
                var overlay=PCReadRecoveredFx(manifest.RecoveredFxWitness!,manifest.RecoveredFxSha256!,spec.SourceSha256);
                foreach(var key in overlay.Keys)
                    if(evidence.ConversionAt(key.Asset,key.At,false,tape) is not null)
                        throw new InvalidDataException("RECOVERED_FX_ORIGINAL_SUPPORTED_POINT");
                evidence.RecoveredFxPoints=overlay;
                evidence.BeginHistoricalClock();
            }
            var books=NRunBooks(input,evidence,chosen,local,modes,tape,funding,FactorialFileSha(manifestPath),
                executionControl:true,additionalPriceCostFloor:RiskFloor,registeredStartAt:forecasts.Min(x=>x.At),
                currentLiquidationRisk:contextTransfer,activeHeldProtection:contextTransfer,conditionalObservedPeak:conditionalPeak);
            var comparisons=new List<object>();
            foreach(string policy in modes)
            foreach(string baseline in new[]{"ACTION_PRIOR_UTILITY_RISK","ACTION_LOCAL_RISK","ACTION_RELATIONAL_UTILITY_RISK"})
            foreach(int cost in new[]{0,2})
                comparisons.Add(QBookComparison(previous,local,baseline,policy,cost));
            if(geometryTransfer)
                foreach(string policy in modes)
                foreach(string baseline in new[]{"POOLED_ALL_UTILITY_RISK","POOLED_SELECTED_UTILITY_RISK"})
                foreach(int cost in new[]{0,2})
                    comparisons.Add(QBookComparison(readbackRoot!,local,baseline,policy,cost));
            if(contextTransfer)
                foreach(string policy in modes)
                foreach(string baseline in new[]{"GEOMETRY_FLAT_UTILITY_RISK","GEOMETRY_KERNEL_UTILITY_RISK"})
                foreach(int cost in new[]{0,2})
                    comparisons.Add(QBookComparison(Path.Combine(manifest.GeometryComparisonDirectory!,spec.Label),local,baseline,policy,cost));
            if(conditionalPeak)
                foreach(string policy in modes)
                foreach(int cost in new[]{0,2})
                    comparisons.Add(QBookComparison(Path.Combine(manifest.ContextComparisonDirectory!,spec.Label),local,policy,policy,cost));
            if(recoveredFx)
                foreach(string policy in modes)
                foreach(int cost in new[]{0,2})
                    comparisons.Add(QBookComparison(Path.Combine(manifest.FxComparisonDirectory!,spec.Label),local,policy,policy,cost));
            object? fxReadback=null;
            if(conditionalPeak&&spec.Label=="CURRENT_EXPOSED")
            {
                const long gap=1794249413177L;
                var hops=input.Routes.Values.SelectMany(x=>x).ToArray();
                var alternative=VerifiedAlternativeRoute("USD",gap,hops,h=>
                {
                    var q=SQuote(evidence,tape,h.Symbol,gap,out _);
                    return q is null?null:(q.Bid,q.Ask);
                });
                fxReadback=new{At=gap,Asset="USD",OfficialMetadataEdges=hops.Distinct().Count(),
                    FreshAlternativeKnown=alternative is not null,Route=alternative?.RouteSymbols,
                    FreshnessRelaxed=false,CurrentContractAppliedAsHistoricalFact=false};
            }
            var report=new{Source=spec.Label,SourceSha256=spec.SourceSha256,Appearances=forecasts.Length,
                DistinctIdentities=joined.Select(x=>x.Target.Action.Identity).Distinct().Count(),ConsistentIdentities=candidates.Count(x=>x.EvidenceStatus!="CONFLICTING_LATER_OUTCOME"),
                SelectedByAny=candidates.Count(x=>x.SelectedByAnyOriginalModel),KnownConditionalExecutions=candidates.Count(x=>x.Observation?.Outcome is not null),
                KnownUnselectedExecutions=candidates.Count(x=>!x.SelectedByAnyOriginalModel&&x.Observation?.Outcome is not null),
                KnownRefusals=candidates.Count(x=>x.Observation?.SupportedRefusal==true),RiskWitnesses=witnesses.Count,
                DistinctRiskTriggers=witnesses.Select(w=>(w.Symbol,w.Side,w.TriggerAt)).Distinct().Count(),
                Counts=counts,Forecasts=rows.Count,SelectedGeometries=chosen.Length,NoSelectedModes=modes.Except(selectedModes).ToArray(),
                RiskFloorReceipts=riskCounts,Books=books,Comparisons=comparisons,AllInRiskCertified=false,
                GeometryTransfer=geometryTransfer,ConservedReadbacksReused=geometryTransfer,
                SameSupportFlatAndKernel=geometryTransfer&&!contextTransfer,
                SameSupportExpandingContextArms=contextTransfer,ContextTransfer=contextTransfer,
                CachedContextDistributions=contextCache.Count,
                ContextArmsUseCurrentLiquidationAndActiveHeldProtection=contextTransfer,
                ConditionalObservedPeakBoundEnabled=conditionalPeak,FrozenContextScoresMatched=matchedContextScores,
                FrozenContextForecastsExact=conditionalPeak,FreshAlternativeFxReadback=fxReadback,
                RecoveredFxPointStudy=recoveredFx,RecoveredFxUses=evidence.RecoveredFxUses.OrderBy(x=>x.Key.At).Select(x=>new{x.Key.Asset,x.Key.At,Uses=x.Value}).ToArray(),
                HistoricalBrokerConversionCertified=false,ManagementEconomicProposalsIntegrated=false,SelectedOnlyMeansOriginalModelSelectionNotFunded=true};
            reports.Add(report);File.WriteAllBytes(Path.Combine(local,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(report,Json));
            Console.WriteLine("POOLED_CAPITAL_SOURCE_COMPLETE "+spec.Label);
        }
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=manifest.Study,GeometryTransfer=geometryTransfer,ConservedReadbacksReused=geometryTransfer,ContextTransfer=contextTransfer,
            ConditionalObservedPeakBoundEnabled=conditionalPeak,RecoveredFxPointStudy=recoveredFx,
            ManifestSha256=FactorialFileSha(manifestPath),Sources=reports,OriginalPoliciesReplayed=0,OriginalLabelsRegenerated=0,
            OriginalPredictorsRefitted=0,IndependentConfirmation=false,ContinuousDrawdownCertified=false,Orders=0,
            SourceBrokerRequests=0,CloudActivated=false},Json));return 0;
    }
}
