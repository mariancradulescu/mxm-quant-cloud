using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record EstateFundingDemand(string Symbol,long At,string Kind,string QuoteAsset,string[] Books);
    public static int RunEstateFundingPlan(string sourcePath,string tapePath,string registryPath,string demandsPath,string output)
    {
        EerInput input;
        using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=new(tapePath),HeldRegistry=LoadValuationRegistry(registryPath)};
        var demands=JsonSerializer.Deserialize<EstateFundingDemand[]>(File.ReadAllBytes(demandsPath),Json)!;
        var targets=new HashSet<(string Symbol,long At,string Side)>();
        var receipts=new List<object>();int supported=0;
        foreach(var d in demands)
        {
            var terms=input.Markets.Single(m=>m.Market.Name==d.Symbol).Market.DatedDevelopment!;
            if(terms.Contract.QuoteAsset!=d.QuoteAsset||d.At<input.Start||d.At>input.End)
                throw new InvalidDataException("ESTATE_FUNDING_TARGET_IDENTITY");
            var quote=source.Charge(d.Symbol,d.QuoteAsset,d.At);
            bool ready;
            if(d.Kind=="ROLLOVER_BID")
            {
                ready=quote.Bid.HasValue||terms.Contract.SwapCalculationType!=1;
                if(!ready)targets.Add((d.Symbol,d.At,"BID"));
            }
            else if(d.Kind=="ROLLOVER_CONVERSION")
            {
                ready=quote.QuoteToEur is not null;
                if(!ready&&input.Routes.TryGetValue(d.QuoteAsset,out var route))
                    foreach(var hop in route)
                        foreach(var side in source.MissingFundingFxSides(hop.Symbol,d.At))targets.Add((hop.Symbol,d.At,side));
            }
            else throw new InvalidDataException("ESTATE_FUNDING_KIND");
            if(ready)supported++;
            receipts.Add(new {d.Symbol,d.At,d.Kind,d.QuoteAsset,Supported=ready});
        }
        var groups=targets.OrderBy(x=>x.Symbol,StringComparer.Ordinal).ThenBy(x=>x.At).ThenBy(x=>x.Side,StringComparer.Ordinal)
            .Select(t=>
            {
                bool closed=source.VerifiedClosedNow(t.Symbol,t.At);
                return new {t.Symbol,Mode=closed?"CLOSED_PREFIX":"OPEN_INTERVAL",Session=t.At,
                    From=t.At-(closed?345600000L:30000L),Through=t.At,Clocks=new[]{t.At},Sides=new[]{t.Side}};
            }).ToArray();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new {SourceSha256=FactorialFileSha(sourcePath),
            RegistrySha256=FactorialFileSha(registryPath),Demands=demands.Length,Supported=supported,Groups=groups,
            Receipts=receipts,Orders=0,CloudActivated=false},Json));
        return 0;
    }

    // Conditional restatement of outstanding recorded funding windows. No
    // new trade, policy run, artificial financing, or historical tariff claim.
    public static int RunEstateFundingRestatement(string sourcePath,string tapePath,string registryPath,string reportsPath,string output)
    {
        string sourceSha=FactorialFileSha(sourcePath);
        EerInput input;using(var f=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(f,Json)!;
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=new(tapePath),HeldRegistry=LoadValuationRegistry(registryPath)};
        var reports=JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(reportsPath),Json)!;
        var rows=new List<object>();int windows=0,resolved=0;
        bool priorSession=Environment.GetEnvironmentVariable("MXM_ECONOMIC_FROZEN_PRIOR_CLOSED_ROLLOVER")=="1";
        var priorReceipts=new List<object>();
        foreach(var report in reports)
        {
            using var stream=File.OpenRead(report);using var doc=JsonDocument.Parse(stream);
            var root=doc.RootElement;
            if(root.GetProperty("SourceSha256").GetString()!=sourceSha||root.GetProperty("Orders").GetInt32()!=0||
                root.GetProperty("CloudActivated").GetBoolean())throw new InvalidDataException("ESTATE_FUNDING_REPORT_BINDING");
            decimal stress=root.GetProperty("Stress").GetDecimal();
            foreach(var book in root.GetProperty("CommonBooks").EnumerateArray())
            {
                var result=book.GetProperty("Result");
                var details=book.GetProperty("Details");
                var outstanding=details.GetProperty("OutstandingFunding").EnumerateArray().ToArray();
                if(outstanding.Length!=result.GetProperty("UnknownFundingWindows").GetInt32())
                    throw new InvalidDataException("ESTATE_FUNDING_WINDOW_COUNT");
                if(outstanding.Length==0)continue;
                var receipts=new List<object>();decimal additional=0m;int known=0;
                foreach(var w in outstanding)
                {
                    string symbol=w.GetProperty("Symbol").GetString()!,asset=w.GetProperty("QuoteAsset").GetString()!;
                    var terms=input.Markets.Single(x=>x.Market.Name==symbol).Market.DatedDevelopment!;
                    if(terms.Contract.QuoteAsset!=asset||!terms.Contract.OriginalBrokerAuthenticated)
                        throw new InvalidDataException("ESTATE_FUNDING_CONTRACT");
                    var registered=w.GetProperty("ChargeEvidence").EnumerateArray().Select(x=>x.GetProperty("At").GetInt64()).ToHashSet();
                    decimal? amount;
                    var prior=priorSession?new Dictionary<(string Symbol,long ChargeAt),long>():null;
                    try {amount=Financing(terms,w.GetProperty("FromExclusive").GetInt64(),w.GetProperty("Through").GetInt64(),
                        w.GetProperty("Side").GetInt32(),w.GetProperty("Units").GetDecimal(),
                        at=>registered.Contains(at)?source.Charge(symbol,asset,at,prior):throw new InvalidDataException("ESTATE_FUNDING_CHARGE_SCOPE"));}
                    catch(ArgumentException){amount=null;}
                    if(amount<0m)amount*=1m+stress;
                    decimal? delta=amount-w.GetProperty("BookedSignedEur").GetDecimal();
                    if(delta is decimal value){known++;additional+=value;resolved++;}
                    windows++;
                    if(priorSession)priorReceipts.Add(new{Symbol=symbol,PositionId=w.GetProperty("PositionId").GetString(),
                        Resolved=amount.HasValue,ChargeEvidence=registered.Order().Select(at=>
                        {
                            var q=source.Charge(symbol,asset,at,prior);
                            return new {At=at,HasBid=q.Bid.HasValue,HasConversion=q.QuoteToEur is not null,
                                Components=source.ValuationComponents(symbol,at)};
                        }).ToArray(),
                        PriorClocks=prior!.OrderBy(x=>x.Key.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Key.ChargeAt)
                            .Select(x=>new{x.Key.Symbol,x.Key.ChargeAt,PriorAt=x.Value}).ToArray()});
                    receipts.Add(new {Symbol=symbol,PositionId=w.GetProperty("PositionId").GetString(),FundingSignedEur=amount,
                        AdditionalFundingSignedEur=delta,Closed=w.GetProperty("ClosedAt").ValueKind!=JsonValueKind.Null});
                }
                // A flat ledger after all outstanding windows are priced has
                // conditional cash P/L, not a new execution or a certified NET.
                bool flat=result.GetProperty("OpenPositions").GetInt32()==0&&result.GetProperty("PendingIntents").GetInt32()==0;
                decimal? cash=known==outstanding.Length?result.GetProperty("CashEur").GetDecimal()+additional:null;
                rows.Add(new {Study=root.GetProperty("Study").GetString(),Stress=stress,Id=book.GetProperty("Id").GetString(),
                    OriginalReportSha256=FactorialFileSha(report),Windows=receipts,Resolved=known,ConditionalRestatedCashEur=cash,
                    FlatConditionalCashPnlEur=flat?cash-300m:null,OriginalNetNotOverwritten=true});
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new {SourceSha256=sourceSha,RegistrySha256=FactorialFileSha(registryPath),
            Windows=windows,ConditionallyResolved=resolved,Rows=rows,Orders=0,CloudActivated=false,
            OriginalPoliciesReplayed=0,HistoricalTariffCertified=false,IndependentConfirmationCertified=false},Json));
        if(priorSession)File.WriteAllBytes(output+".residual.json",JsonSerializer.SerializeToUtf8Bytes(new{ConditionalPriorClosedSession=true,HistoricalTariffCertified=false,Orders=0,Rows=priorReceipts},Json));
        return 0;
    }
}
