using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    // Enumerate only officially bound hop metadata already in this source.
    // Shortest available route, then stable symbol order; never best P/L/rate.
    static NativeOriginalFxRate? VerifiedAlternativeRoute(string asset,long at,EerHop[] hops,
        Func<EerHop,(decimal Bid,decimal Ask)?> quote)
    {
        if(asset=="EUR")return new(1m,1m,Array.Empty<string>());
        if(hops.GroupBy(h=>h.Symbol,StringComparer.Ordinal).Any(g=>g.Select(h=>(h.BaseAsset,h.QuoteAsset)).Distinct().Count()!=1))return null;
        var edges=hops.Distinct().OrderBy(h=>h.Symbol,StringComparer.Ordinal).ToArray();
        var rates=new Dictionary<string,(decimal Bid,decimal Ask)?>(StringComparer.Ordinal);
        var queue=new Queue<(string Asset,decimal Credit,decimal Debit,string[] Symbols,string[] Assets)>();
        queue.Enqueue((asset,1m,1m,Array.Empty<string>(),new[]{asset}));
        while(queue.Count>0)
        {
            var state=queue.Dequeue();if(state.Symbols.Length>=4)continue;
            foreach(var hop in edges.Where(h=>h.BaseAsset==state.Asset||h.QuoteAsset==state.Asset))
            {
                string next=hop.BaseAsset==state.Asset?hop.QuoteAsset:hop.BaseAsset;
                if(string.IsNullOrWhiteSpace(next)||state.Assets.Contains(next,StringComparer.Ordinal))continue;
                if(!rates.TryGetValue(hop.Symbol,out var rate))rates.Add(hop.Symbol,rate=quote(hop));
                if(rate is not { } pair||pair.Bid<=0m||pair.Ask<pair.Bid)continue;
                decimal credit=hop.BaseAsset==state.Asset?state.Credit*pair.Bid:state.Credit/pair.Ask;
                decimal debit=hop.BaseAsset==state.Asset?state.Debit*pair.Ask:state.Debit/pair.Bid;
                var names=state.Symbols.Append(hop.Symbol).ToArray();
                if(next=="EUR")return credit>0m&&debit>=credit?new(credit,debit,names):null;
                queue.Enqueue((next,credit,debit,names,state.Assets.Append(next).ToArray()));
            }
        }
        return null;
    }
    sealed partial class EerEvidence
    {
        public bool RecoverAlternateOfficialFx {get;init;}
        NativeOriginalFxRate? AlternativeOfficialFx(string asset,long at,bool charge)
        {
            if(!RecoverAlternateOfficialFx&&Environment.GetEnvironmentVariable("MXM_ECONOMIC_ALTERNATE_HELD_FX")!="1")return null;
            (decimal,decimal)? Pair(EerHop hop)
            {
                if(charge)
                {
                    var q=FundingAt(hop.Symbol,at);
                    if(q?.FundingPrice(false,7_200_000L,7_200_000L) is decimal b&&
                        q.FundingPrice(true,7_200_000L,7_200_000L) is decimal a&&a>=b)return (b,a);
                    var mb=MarketPrice(hop.Symbol,true,at,q?.LatestBidPrefix);var ma=MarketPrice(hop.Symbol,false,at,q?.LatestAskPrefix);
                    return mb is not null&&ma is not null&&ma.Price>=mb.Price?(mb.Price,ma.Price):null;
                }
                var pair=ComposedHeldPair(hop.Symbol,at,out bool conflict);
                if(conflict)return null;
                if(pair is not null)return (pair.Bid,pair.Ask);
                if(!VerifiedClosedNow(hop.Symbol,at))return null;
                var bid=MarketPrice(hop.Symbol,true,at);var ask=MarketPrice(hop.Symbol,false,at);
                return bid is not null&&ask is not null&&ask.Price>=bid.Price?(bid.Price,ask.Price):null;
            }
            return VerifiedAlternativeRoute(asset,at,Input.Routes.Values.SelectMany(x=>x).ToArray(),Pair);
        }
        public object ValuationComponents(string symbol,long at)
        {
            var contract=marketCalendars.GetValueOrDefault(symbol)?.Market.DatedDevelopment?.Contract;
            var assets=new[]{contract?.QuoteAsset,contract is not null&&NativeBrokerContractCosts.RequiresUsdCommissionRate(contract)?"USD":null,
                contract is {PreciseMinimumWire:>0}?contract.MinimumCommissionAsset:null}.OfType<string>().Distinct().ToArray();
            var names=new[]{symbol}.Concat(assets.SelectMany(a=>Input.Routes.GetValueOrDefault(a)??Array.Empty<EerHop>()).Select(h=>h.Symbol))
                .Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            object Side(string name,bool bid)
            {
                var grid=At(name,at);long? gridAt=grid is null?null:bid?grid.BidAt:grid.AskAt;
                bool tapeConflict=false,registryConflict=false;
                var raw=ValuationTape?.InspectPrefix(name,bid,at,345_600_000L,out tapeConflict);
                var registered=HeldRegistry?.InspectAt(name,bid,at,out registryConflict);
                var supported=MarketPrice(name,bid,at);
                return new{Side=bid?"BID":"ASK",GridPresent=grid is not null,GridObservedAt=gridAt,
                    GridFresh=gridAt.HasValue&&gridAt<=at&&at-gridAt<=30_000L,
                    TickCoveredPrefix=raw is not null,TickObservedAt=raw?.At,TickWallAgeMs=raw is null?(long?)null:at-raw.At,TapeConflict=tapeConflict,
                    RegistryCoveredPrefix=registered is not null,RegistryObservedAt=registered?.At,
                    RegistryWallAgeMs=registered is null?(long?)null:at-registered.At,
                    RegistryFresh=registered is not null&&at-registered.At<=30_000L,RegistryConflict=registryConflict,
                    MarketTimeSupported=supported is not null,MarketOpenAgeMs=supported?.OpenAgeMs,
                    UsedVerifiedClosedSessions=supported?.UsedClosedSessions};
            }
            return new{symbol,at,RequiredAssets=assets,Symbols=names.Select(name=>new{Symbol=name,
                CalendarValid=marketTimeCalendars.GetValueOrDefault(name)?.Valid==true,VerifiedClosed=VerifiedClosedNow(name,at),
                Sides=new[]{Side(name,true),Side(name,false)}}).ToArray()};
        }
    }
    public static int RunValuationCauseRecovery(string sourcePath,string tapePath,string registryPath,string demandsPath,string output,bool frozenWallTimeFx=false)
    {
        if(Environment.GetEnvironmentVariable("MXM_ECONOMIC_ALTERNATE_HELD_FX")=="1")throw new InvalidDataException("VALUATION_BASELINE_MUST_BE_ORIGINAL");
        EerInput input;using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        var registry=LoadValuationRegistry(registryPath);using var tape=new EerProtectionTape(tapePath);
        var baseline=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,HeldRegistry=registry};
        var recovery=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,HeldRegistry=registry,RecoverAlternateOfficialFx=true,
            AllowBothCoveredHeldMarks=frozenWallTimeFx,AllowConditionalMarketTimeHeldMarks=frozenWallTimeFx,AllowFrozenWallTimeFx=frozenWallTimeFx};
        var demands=JsonSerializer.Deserialize<HeldDemand[]>(File.ReadAllBytes(demandsPath),Json)!;
        var statuses=new Dictionary<string,int>();var rows=new List<object>();int before=0,after=0;
        foreach(var demand in demands)
        {
            baseline.BeginHistoricalClock();recovery.BeginHistoricalClock();
            var a=baseline.InspectHeldMark(demand.Symbol,demand.At,includeQuote:true);
            var b=recovery.InspectHeldMark(demand.Symbol,demand.At,includeQuote:true);
            if(a.EvidenceSha256 is not null){before++;if(a.Quote!=b.Quote)throw new InvalidDataException("VALUATION_PRIOR_MARK_PARITY");}
            if(b.EvidenceSha256 is not null)after++;
            string key=a.Status+" -> "+b.Status;statuses[key]=statuses.GetValueOrDefault(key)+1;
            if(a.EvidenceSha256 is null)rows.Add(new{demand.Symbol,demand.At,Before=a.Status,After=b.Status,
                Recovered=b.EvidenceSha256 is not null,ConditionalMarkSha256=b.EvidenceSha256,
                Components=baseline.ValuationComponents(demand.Symbol,demand.At)});
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_VALUATION_CAUSE_RECOVERY_1",
            SourceSha256=FactorialFileSha(sourcePath),RegistrySha256=FactorialFileSha(registryPath),DemandSha256=FactorialFileSha(demandsPath),
            DistinctSymbolClocks=demands.Length,ResolvedBefore=before,ResolvedAfter=after,AdditionalResolved=after-before,Statuses=statuses,
            OriginalUsableMarksPreserved=true,PricesPublished=false,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
            EquityRestatementPending=true,Orders=0,CloudActivated=false,Rows=rows},Json));
        return 0;
    }
    public static int RunAlternativeFxParity()
    {
        var edges=new[]{new EerHop("GBPUSD","GBP","USD"),new EerHop("EURGBP","EUR","GBP"),new EerHop("EURUSD","EUR","USD")};
        var result=VerifiedAlternativeRoute("USD",100,edges,h=>h.Symbol switch{"EURUSD"=>null,"EURGBP"=>(.8m,.81m),_=>(1.2m,1.21m)});
        if(result is null||!result.RouteSymbols.SequenceEqual(new[]{"GBPUSD","EURGBP"})||result.CreditToEur!=1m/1.21m/.81m||
            result.DebitToEur!=1m/1.2m/.8m||VerifiedAlternativeRoute("JPY",100,edges,_=>(1m,1m)) is not null||
            VerifiedAlternativeRoute("USD",100,edges.Append(new("EURUSD","JPY","USD")).ToArray(),_=>(1m,1m)) is not null)
            throw new InvalidDataException("ALTERNATE_OFFICIAL_FX_PARITY");
        Console.WriteLine("ALTERNATE_OFFICIAL_FX_PARITY deterministic shortest route, inverse bid/ask, unknown asset and metadata conflict passed");return 0;
    }
}
