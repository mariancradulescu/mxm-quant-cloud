using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    sealed record TFundingManifest(string BaseSource,string FundedSource,string Plan,string TickDirectory,string FrozenRoster,
        string[] FrozenBooks,string BaseSha256,string FundedSha256,string RegistrySha256);
    public static int RunMonetaryFundingTransfer(string manifestPath,string output)
    {
        var clock=Stopwatch.StartNew();
        var m=JsonSerializer.Deserialize<TFundingManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(FactorialFileSha(m.BaseSource)!=m.BaseSha256||FactorialFileSha(m.FundedSource)!=m.FundedSha256||
            m.BaseSha256!="a3bc3a335d35484a2ee77d0d11e703a181cf2576c5e3c30f46426a0aec9e3119"||
            m.RegistrySha256!="70b9584c73efa7ddad357a42346287356074c6c341c02e9642a8ae79575a007f")
            throw new InvalidDataException("MONETARY_FUNDING_TRANSFER_INPUT_BINDING");
        var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(m.BaseSource),Json)!;
        var fundedInput=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(m.FundedSource),Json)!;
        var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(m.Plan),Json)!;
        if(input.Start!=fundedInput.Start||input.End!=fundedInput.End||plan.Start!=input.Start||plan.End!=input.End||
            JsonSerializer.Serialize(input.Markets,Json)!=JsonSerializer.Serialize(fundedInput.Markets,Json))
            throw new InvalidDataException("MONETARY_FUNDING_TRANSFER_CONTRACTS_OR_PRICES_CHANGED");
        var evidence=new EerEvidence(input);
        using var tape=new EerProtectionTape(m.TickDirectory);
        // Keep executable frames strictly on the original evidence path.
        // Market-time/prefix recovery is confined to the funding delegate.
        var funding=new EerEvidence(fundedInput){ValuationTape=tape,MarketTimeFx=true};
        var selected=JsonSerializer.Deserialize<TFrozenSelection[]>(File.ReadAllBytes(m.FrozenRoster),Json)!
            .Where(x=>x.Selected&&x.Model is "NET_PRIOR_RAW" or "NET_CONTEXT_RAW").ToArray();
        if(selected.Length==0)throw new InvalidDataException("MONETARY_FUNDING_FROZEN_ROSTER_EMPTY");
        var panel=new NativePartialPricePanel(input.Markets.Select(x=>new NativeSourceSeries(x.Market.Name,x.Market.OfficialAssetClass,x.Market.H1)));
        var rows=new List<NRow>();var bindings=new List<object>();
        foreach(var group in selected.GroupBy(x=>(x.Symbol,x.H)))
        {
            var market=input.Markets.Single(x=>x.Market.Name==group.Key.Symbol);int h=group.Key.H;
            var bars=market.Market.H1.ToDictionary(x=>x.CloseAt);
            var states=market.Market.H1.Select(b=>panel.State(group.Key.Symbol,b.CloseAt,b.CloseAt+EurOffset))
                .OfType<NativePartialPriceState>().Where(x=>x.Features.Take(5).All(f=>f.HasValue)).ToArray();
            var history=states.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
            var money=new Dictionary<long,NHistory>();
            foreach(var p in history)
            {
                var q=JQuotes(evidence,group.Key.Symbol,p.State.Origin+EurOffset,h);
                var cash=q is null?null:JMoneyBoth(evidence,market,q,p.State.Origin+EurOffset,h,out _);
                if(cash is not null)money.Add(p.State.Origin,new(p,cash));
            }
            foreach(var f in group)
            {
                var state=states.Single(x=>x.Origin+EurOffset==f.At);
                // Frozen forecast parity is not a new policy: explicitly keep historical RAW168.
                var train=XSelectSupport(history.Where(x=>x.AvailableAt+EurOffset<f.At&&x.State.Origin<state.Origin),
                    x=>money.ContainsKey(x.State.Origin),false);
                var w=JWeights(train,state,f.Model=="NET_CONTEXT_RAW");
                var forecast=NEstimate(w,money,JEstimate(w,f.Side,f.Target,f.Risk),f.At);
                var row=TRow(evidence,market,state,h,f.Phase,f.Model+"_FUND_SOURCE_SUPPORTED",forecast,0m,
                    JReadPath(panel,bars,state,h),money.GetValueOrDefault(state.Origin));
                if(!row.Selected||Math.Abs(row.Forecast.Net-f.Net)>1e-18m||Math.Abs(row.Forecast.Uncertainty-f.Uncertainty)>1e-15m||
                    row.Forecast.LatestEvidenceAt!=f.LatestEvidenceAt||row.Margin!=f.Margin||Math.Abs(row.ReservedRisk-f.ReservedRisk)>1e-18m)
                    throw new InvalidDataException("MONETARY_FUNDING_FROZEN_FORECAST_CHANGED");
                rows.Add(row);
            }
            Console.WriteLine("FROZEN_FUNDING_TRANSFER_SYMBOL_COMPLETE "+group.Key.Symbol+" H"+h);
        }
        foreach(string path in m.FrozenBooks)
        {
            using var book=JsonDocument.Parse(File.ReadAllBytes(path));
            foreach(var debt in book.RootElement.GetProperty("FundingDebts").EnumerateArray())
            {
                string id=debt.GetProperty("Id").GetString()!;
                var identity=NPositionOrigin(id);var f=selected.Single(x=>x.At==identity.At&&x.Symbol==identity.Symbol&&x.H==identity.H&&id.StartsWith(x.Model+"/",StringComparison.Ordinal));
                var market=input.Markets.Single(x=>x.Market.Name==f.Symbol);var terms=market.Market.DatedDevelopment!;
                long opened=debt.GetProperty("OpenAt").GetInt64(),closed=debt.GetProperty("ClosedAt").GetInt64();
                var quotes=new List<object>();
                decimal? before=Financing(terms,opened,closed,f.Side,terms.Contract.MinimumUnits,t=>evidence.Charge(f.Symbol,terms.Contract.QuoteAsset,t),opened);
                decimal? after=Financing(terms,opened,closed,f.Side,terms.Contract.MinimumUnits,t=>{
                    var a=evidence.Charge(f.Symbol,terms.Contract.QuoteAsset,t);var b=funding.Charge(f.Symbol,terms.Contract.QuoteAsset,t);
                    quotes.Add(new{At=t,Old=a,Supported=b});return b;},opened);
                bindings.Add(new{Id=id,OpenedAt=opened,ClosedAt=closed,BeforeSignedFunding=before,AfterSignedFunding=after,ChargeQuotes=quotes,
                    PreviouslyBooked=debt.GetProperty("BookedFunding").GetDecimal(),ZeroAssumed=false});
            }
        }
        string dir=Path.GetDirectoryName(Path.GetFullPath(output))!;Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,"targeted-debts.json"),JsonSerializer.SerializeToUtf8Bytes(bindings,Json));
        var books=NRunBooks(input,evidence,rows.ToArray(),dir,new[]{"NET_PRIOR_RAW_FUND_SOURCE_SUPPORTED","NET_CONTEXT_RAW_FUND_SOURCE_SUPPORTED"},
            tape,funding,FactorialFileSha(manifestPath));
        clock.Stop();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_MONETARY_FUNDING_TRANSFER_1",Book=books,
            FrozenSelected=selected.Length,Reconstructed=rows.Count,FrozenForecastsExact=true,ForecastsReoptimized=false,
            NewFundingEvidenceOnly=true,AdmissionAndFillFramesUnchanged=true,OriginalPolicyBooksReplayed=false,
            SourceSha256=m.BaseSha256,FundedSourceSha256=m.FundedSha256,RegistrySha256=m.RegistrySha256,
            NativeSeconds=clock.Elapsed.TotalSeconds,PeakWorkingSetBytes=Process.GetCurrentProcess().PeakWorkingSet64,
            ManifestSha256=FactorialFileSha(manifestPath),MinimumRows=24,MinimumDays=5,
            FullTypedVersusLegacyFundingQualification=false,HistoricalTariffCertified=false,IndependentConfirmation=false,
            ContinuousDrawdownCertified=false,Orders=0,SourceBrokerRequests=0,CloudActivated=false},Json));
        return 0;
    }
}
