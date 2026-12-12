using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;
internal static partial class Program
{
    record MetaMarket(string Name,Terms? DatedDevelopment);
    record MetaEntry(MetaMarket Market,long TermsAcquiredAt);
    record MetaQuote(long At,long? BidAt,long? AskAt);
    record MetaTape(string Name,MetaQuote[]? Quotes,MetaQuote[]? FundingQuotes);
    record MetaSource(MetaEntry[] Markets,MetaTape[]? Tapes);
    static int ExtractTerms(string source,string terms,string inventory)
    {
        using var stream=File.OpenRead(source);
        var original=JsonSerializer.Deserialize<MetaSource>(stream,J)??throw new InvalidDataException("ANNUAL_TERMS_SOURCE");
        var captures=new List<Captured>();
        foreach(var e in original.Markets)
        {
            if(e.Market.DatedDevelopment is not {} d||e.TermsAcquiredAt<=0)continue;
            Check(e.Market.Name==d.Contract.Symbol,"ANNUAL_TERMS_SYMBOL");
            captures.Add(new(e.Market.Name,d.Contract.ObservedAtUtcMs,e.TermsAcquiredAt,
                d with{Contract=d.Contract with{ObservedAtUtcMs=e.TermsAcquiredAt}}));
        }
        Write(terms,captures);
        Write(inventory,new{SourceSha256=Convert.ToHexString(SHA256.HashData(File.OpenRead(source))).ToLowerInvariant(),
            MetadataOnly=true,RawProtectionTapesRestored=false,HistoricalApplicabilityCertified=false,
            Markets=captures.Select(c=>new{c.Symbol,c.SourceAcquiredAt,c.SourceProjectedAt,c.Terms.SourceRun,c.Terms.Digest}).ToArray(),
            NormalizedTapeScopes=(original.Tapes??Array.Empty<MetaTape>()).Select(t=>new{
                Symbol=t.Name,QuoteRows=(t.Quotes??Array.Empty<MetaQuote>()).Length,
                QuoteFrom=(t.Quotes??Array.Empty<MetaQuote>()).Select(q=>(long?)q.At).Min(),
                QuoteUntil=(t.Quotes??Array.Empty<MetaQuote>()).Select(q=>(long?)q.At).Max(),
                FundingRows=(t.FundingQuotes??Array.Empty<MetaQuote>()).Length,
                FundingFrom=(t.FundingQuotes??Array.Empty<MetaQuote>()).Select(q=>(long?)q.At).Min(),
                FundingUntil=(t.FundingQuotes??Array.Empty<MetaQuote>()).Select(q=>(long?)q.At).Max(),
                DirectExecutablePriceAuthorityNotInferredFromTimestampScope=true}).ToArray(),Orders=0});
        return 0;
    }
}
