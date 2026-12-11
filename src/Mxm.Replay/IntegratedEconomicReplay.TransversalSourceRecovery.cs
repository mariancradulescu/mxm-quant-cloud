using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record TransversalSourceDemand(string Source,string Symbol,long At,int[] Costs,string[] Roles);
    sealed partial class EerProtectionTape
    {
        public object SourceSideEvidence(string symbol,bool bid,long at)=>Side(symbol,bid).ValuationSideEvidence(at);
    }
    // Read the original inputs and receipts; never regenerate a policy, fill or
    // reward. V1 and V2 differ only in which independent features are available.
    public static int RunTransversalSourceRecovery(string manifestPath,string demandsPath,string output)
    {
        var manifestBytes=File.ReadAllBytes(manifestPath);
        using var manifestDocument=JsonDocument.Parse(manifestBytes);
        bool quoteOnly=manifestDocument.RootElement.TryGetProperty("Study",out var study)&&
            study.ValueKind==JsonValueKind.String&&study.GetString()=="OWNER_HELD_GAP_CAUSAL_READBACK_1";
        var manifest=JsonSerializer.Deserialize<SManifest>(manifestBytes,Json)!;
        var demands=JsonSerializer.Deserialize<TransversalSourceDemand[]>(File.ReadAllBytes(demandsPath),Json)!;
        if(manifest.Sources.Length!=(quoteOnly?1:2)||demands.Length==0||demands.Any(d=>d.At<=0||d.Costs.Length==0||
            d.Costs.Any(c=>c is not (0 or 2))||d.Roles.Length==0)||
            demands.Select(d=>(d.Source,d.Symbol,d.At)).Distinct().Count()!=demands.Length)
            throw new InvalidDataException("TRANSVERSAL_SOURCE_DEMAND_IDENTITY");
        var featureReports=new List<object>();var quoteReports=new List<object>();
        foreach(var spec in manifest.Sources)
        {
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("TRANSVERSAL_SOURCE_HASH");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            if(!quoteOnly)
            {
            var series=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
            var legacy=new NativePartialPricePanel(series,NativePriceFeatureAvailability.HistoricalCoupledV1);
            var current=new NativePartialPricePanel(series,NativePriceFeatureAvailability.IndependentV2);
            foreach(var market in input.Markets)
            {
                var before=new long[9];var after=new long[9];var gained=new long[9];
                var supportedBefore=new long[16];var supportedAfter=new long[16];
                long states=0,unavailable=0,regimeChanges=0;
                foreach(long origin in market.Market.H1.Select(b=>b.CloseAt).Distinct().OrderBy(t=>t))
                {
                    var a=legacy.State(market.Market.Name,origin,origin+1);
                    var b=current.State(market.Market.Name,origin,origin+1);
                    if(a is null||b is null)
                    {
                        if(a is not null||b is not null)throw new InvalidDataException("TRANSVERSAL_STATE_AVAILABILITY_PARITY");
                        unavailable++;continue;
                    }
                    if(a.Anchor!=b.Anchor||a.Scale!=b.Scale)throw new InvalidDataException("TRANSVERSAL_STATE_BASIS_PARITY");
                    states++;
                    for(int i=0;i<9;i++)
                    {
                        if(a.Features[i].HasValue)
                        {
                            before[i]++;
                            if(a.Features[i]!=b.Features[i])throw new InvalidDataException("TRANSVERSAL_EXISTING_FEATURE_VALUE_PARITY");
                        }
                        if(b.Features[i].HasValue)after[i]++;
                        if(a.Features[i] is null&&b.Features[i].HasValue)gained[i]++;
                    }
                    for(int mask=0;mask<16;mask++)
                    {
                        if(NativePartialPriceModel.Supports(a,mask))supportedBefore[mask]++;
                        if(NativePartialPriceModel.Supports(b,mask))supportedAfter[mask]++;
                    }
                    if(PCRegime(a,1)!=PCRegime(b,1)||PCRegime(a,-1)!=PCRegime(b,-1))regimeChanges++;
                }
                featureReports.Add(new{Source=spec.Label,Symbol=market.Market.Name,SourceBars=market.Market.H1.Length,
                    States=states,UnavailableStates=unavailable,Before=before,After=after,Gained=gained,
                    SupportedMasksBefore=supportedBefore,SupportedMasksAfter=supportedAfter,
                    ExistingFeatureValuesChanged=0,ContextRegimeChangedOrigins=regimeChanges});
            }
            }
            var evidence=new EerEvidence(input);
            using var tape=new EerProtectionTape(spec.TickDirectory);
            var diagnostic=new EerEvidence(input){ValuationTape=tape};
            foreach(var demand in demands.Where(d=>d.Source==spec.Label))
            {
                var market=input.Markets.Single(m=>m.Market.Name==demand.Symbol);
                var contract=market.Market.DatedDevelopment?.Contract;
                string[] requiredAssets=new[]{contract?.QuoteAsset,"USD",contract?.MinimumCommissionAsset}
                    .OfType<string>().Distinct().ToArray();
                var hops=quoteOnly?input.Routes.Values.SelectMany(x=>x).Distinct().ToArray():
                    requiredAssets.SelectMany(a=>input.Routes.GetValueOrDefault(a)??Array.Empty<EerHop>()).Distinct().ToArray();
                string[] names=new[]{demand.Symbol}.Concat(hops.Select(h=>h.Symbol))
                    .Distinct(StringComparer.Ordinal).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
                var components=names.Select(name=>new{Symbol=name,
                    Bid=tape.SourceSideEvidence(name,true,demand.At),Ask=tape.SourceSideEvidence(name,false,demand.At),
                    Grid=evidence.At(name,demand.At) is { } q?new{q.BidAt,q.AskAt,Fresh=JFresh(q,demand.At)}:null,
                    NativeFreshPairKnown=tape.QuoteAt(name,demand.At) is not null}).ToArray();
                // Read-only diagnostic: candidate routes must have covered, fresh, nonconflicting raw sides.
                // Do not install an alternative or rewrite the original monetary book.
                var alternatives=quoteOnly?requiredAssets.Select(asset=>new{Asset=asset,Route=VerifiedAlternativeRoute(asset,demand.At,hops,hop=>
                    tape.QuoteAt(hop.Symbol,demand.At) is { } pair?(pair.Bid,pair.Ask):null)?.RouteSymbols}).ToArray():null;
                foreach(int cost in demand.Costs)
                {
                    evidence.BeginHistoricalClock();
                    var grid=NCurrent(evidence,market,demand.At,cost);
                    var raw=SCurrent(evidence,tape,market,demand.At,cost,0,out string rawStatus,valuationOnly:true);
                    var longClose=SCurrent(evidence,tape,market,demand.At,cost,1,out string longStatus,heldExit:true);
                    var shortClose=SCurrent(evidence,tape,market,demand.At,cost,-1,out string shortStatus,heldExit:true);
                    quoteReports.Add(new{demand.Source,demand.Symbol,demand.At,Cost=cost,demand.Roles,
                        GridMonetaryFrameKnown=grid is not null,RawValuationKnown=raw is not null,RawValuationStatus=rawStatus,
                        LongCloseKnown=longClose is not null,LongCloseStatus=longStatus,
                        ShortCloseKnown=shortClose is not null,ShortCloseStatus=shortStatus,
                        TermsKnownAt=contract?.ObservedAtUtcMs,MinimumUnits=contract?.MinimumUnits,
                        DatedMarginObservations=market.Market.DatedDevelopment?.Margin.Length,
                        Components=components,ValuationComponents=diagnostic.ValuationComponents(demand.Symbol,demand.At),
                        FreshRawAlternativeRoutes=alternatives,
                        OriginalBookChanged=false,RecoveredMarkApplied=false,PricesPublished=false});
                }
            }
        }
        if(quoteReports.Count!=demands.Sum(d=>d.Costs.Length))throw new InvalidDataException("TRANSVERSAL_SOURCE_DEMAND_ROSTER");
        Directory.CreateDirectory(output);
        File.WriteAllBytes(Path.Combine(output,"native-source-readback.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study=quoteOnly?"OWNER_HELD_GAP_CAUSAL_READBACK_1":"OWNER_TRANSVERSAL_SOURCE_RECOVERY_1",ManifestSha256=FactorialFileSha(manifestPath),
            DemandsSha256=FactorialFileSha(demandsPath),FeatureSemanticsBefore="HISTORICAL_COUPLED_V1",
            FeatureSemanticsAfter="INDEPENDENT_V2",FeatureNames=new[]{"Return1OverTrueRange","Return4OverTrueRange",
                "Efficiency12","RelativeTickActivity6","RelativeTrueRange6","OwnClassPeers","OtherClassPeers",
                "OwnClassPeersLag1","OtherClassPeersLag1"},Direct1058ContextFeatures=new[]{0,4},
            FeatureReports=featureReports,QuoteReports=quoteReports,OriginalPolicyEvaluations=0,
            SourceBrokerRequests=0,Orders=0,CloudActivated=false,EconomicImpactCertified=false,
            ContinuousDrawdownCertified=false,NativeCloudAccessCertified=false},Json));
        return 0;
    }
}
