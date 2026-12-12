using System.IO.Compression;
using Mxm.Core;
internal static partial class Program
{
    record ChargeCase(string PositionId,string Symbol,int Side,decimal Units,long OpenedAt,long FromExclusive,long ThroughInclusive,
        Dictionary<string,NativeResearchRolloverObservation> OriginalFixings);
    static bool SameRate(NativeOriginalFxRate? a,NativeOriginalFxRate? b)=>a is null?b is null:
        b is not null&&a.CreditToEur==b.CreditToEur&&a.DebitToEur==b.DebitToEur&&a.RouteSymbols.SequenceEqual(b.RouteSymbols);
    static int DiagnoseChargeAuthority(string work,string output)
    {
        Directory.CreateDirectory(output);var env=new EnvironmentData(work,true);
        var c=Read<ChargeCase>(Path.Combine(work,"charge-case.json"));var terms=env.TermsBy[c.Symbol].Terms;
        var clocks=NativeBrokerContractCosts.DeclaredResearchSwapClocks(env.Scenario(c.Symbol),c.FromExclusive,c.ThroughInclusive,
            c.Side,c.Units,terms.AccountSwapFree,c.OpenedAt);
        Check(clocks is not null&&clocks.Length==1,"CHARGE_ONE_AUTHENTIC_SCHEDULED_CLOCK");
        var rows=new List<object>();long scanned=0;
        using var raw=File.OpenRead(Path.Combine(work,env.M.Ticks));
        using var stream=new GZipStream(raw,CompressionMode.Decompress,true);
        using var reader=new BinaryReader(stream);Tick? next=Next(reader);
        foreach(long at in clocks!)
        {
            while(next is not null&&next.At<=at){env.Update(next);next=Next(reader);scanned++;}
            var direct=env.Direct(c.Symbol,at);var fx=env.Fx(terms.Contract.QuoteAsset,at);
            decimal? oldBid=direct?.Bid;
            var old=c.OriginalFixings[c.Symbol+":"+at];
            Check(old.At==at&&old.Quote.Bid==oldBid&&SameRate(old.Quote.QuoteToEur,fx),"CHARGE_ORIGINAL_FIXING_RECONCILED_WITH_SOURCE");
            var point=env.Points[c.Symbol][0];var authority=env.DirectAuthorityAt(c.Symbol,at);
            bool bidEligible=point.Value is >0m&&point.At<=at&&at-point.At<=Age&&authority.BidCoverage&&
                !authority.Causes.Contains("DIRECT_CROSSED_BID_ASK");
            decimal? bid=bidEligible?point.Value:null;
            decimal? Tax(decimal? fixingBid)=>NativeBrokerContractCosts.DeclaredResearchAccruedSwapEur(env.Scenario(c.Symbol),
                c.FromExclusive,c.ThroughInclusive,c.Side,c.Units,terms.AccountSwapFree,terms.AccountType,terms.MoneyDigits,
                terms.PriceDigits,t=>t==at?new NativeResearchRolloverObservation(t,new(fixingBid,fx)):null,c.OpenedAt);
            rows.Add(new{c.PositionId,c.Symbol,c.Side,c.Units,c.OpenedAt,c.FromExclusive,c.ThroughInclusive,ChargeAt=at,
                OriginalSourceFixingReconciled=true,FullInstrumentQuoteKnown=direct.HasValue,IndependentBidEligible=bidEligible,
                QuoteAssetFxKnown=fx is not null,FxRoute=fx?.RouteSymbols,
                OriginalSignedModelTaxEur=Tax(oldBid),IndependentBidSignedModelTaxEur=Tax(bid),
                InstrumentAuthority=authority,FxSourceAuthorities=env.CurrencyGraph.Select(p=>new{p.Symbol,p.BaseAsset,p.QuoteAsset,
                    Authority=env.DirectAuthorityAt(p.Symbol,at)}).ToArray(),
                SwapCalculationType=terms.Contract.SwapCalculationType,SwapRatePresent=(c.Side>0?terms.Contract.LongSwap:terms.Contract.ShortSwap).HasValue,
                AccountSwapFree=terms.AccountSwapFree,AccountType=terms.AccountType,MoneyDigits=terms.MoneyDigits,
                NoRawBidAskOrRatePublished=true,NoFreshnessRelaxation=true,NoPortfolioNetAdjustment=true});
        }
        Write(Path.Combine(output,"charge-authority.json"),rows);
        Write(Path.Combine(output,"summary.json"),new{Study="OWNER_EXISTING_CHARGE_AUTHORITY_1",Cases=1,ScheduledCharges=clocks!.Length,
            NormalizedSourceRecordsScanned=scanned,OriginalObservationReconciled=true,StrategiesReplayed=0,ModelsRefitted=0,
            CanonicalTicksDecoded=0,SourceBrokerRequests=0,Orders=0,RawPricesPublished=false,HistoricalBrokerAuthorityCertified=false,
            PortfolioNetAdjusted=false,IndependentConfirmation=false,CloudActivated=false});
        return 0;
    }
}
