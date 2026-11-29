using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record ArchivedQuoteEpisode(string PositionId,string Symbol,string Family,long? DecisionAt,
        long OpenAt,long CloseAt,decimal Units,decimal? NetEur,decimal? ExplicitExecutionCostsEur);
    sealed record ArchivedQuoteBook(string Id,decimal Stress,decimal SpreadEur,decimal SlippageEur,ArchivedQuoteEpisode[] Episodes);
    sealed record ArchivedQuoteInput(string Study,string SourceSha256,ArchivedQuoteBook[] Books);
    sealed class QuoteEndpointStats
    {
        public int Points,PreferredKnown,PreferredZero,PreferredZeroEqualClock,PreferredZeroDifferentClock,GridKnown,TickKnown,
            GridZeroTickPositive,GridPositiveTickZero,ConflictingSameSideClock,MonetaryPreferred,MonetaryGridZeroTickPositive;
        public decimal PreferredSlippageDebitEquivalentEur,GridZeroTickPositiveAlternateDebitEquivalentEur;
        public object Report()=>new {Points,PreferredKnown,PreferredZero,PreferredZeroEqualClock,PreferredZeroDifferentClock,
            GridKnown,TickKnown,GridZeroTickPositive,GridPositiveTickZero,ConflictingSameSideClock,MonetaryPreferred,
            MonetaryGridZeroTickPositive,PreferredSlippageDebitEquivalentEur,GridZeroTickPositiveAlternateDebitEquivalentEur};
    }
    sealed class QuoteEpisodeStats
    {
        public int Count,NetKnown,Positive,Negative;
        public decimal Net,ExecutionCosts;
        public int CostsKnown;
        public void Add(ArchivedQuoteEpisode e)
        {
            Count++;
            if(e.NetEur is decimal net){NetKnown++;Net+=net;if(net>0m)Positive++;if(net<0m)Negative++;}
            if(e.ExplicitExecutionCostsEur is decimal costs){CostsKnown++;ExecutionCosts+=costs;}
        }
        public object Report()=>new {Count,NetKnown,Positive,Negative,KnownNetSubtotalEur=Net,CostsKnown,KnownExecutionCostSubtotalEur=ExecutionCosts};
    }
    public static int RunArchivedQuoteAttribution(string sourcePath,string tapePath,string episodePath,string output)
    {
        var request=JsonSerializer.Deserialize<ArchivedQuoteInput>(File.ReadAllBytes(episodePath),Json)
            ??throw new InvalidDataException("ARCHIVED_QUOTE_REQUEST");
        string sourceHash=FactorialFileSha(sourcePath);
        if(request.Study!="OWNER_ARCHIVED_EXECUTION_QUOTE_ATTRIBUTION_1"||request.SourceSha256!=sourceHash||
            request.Books.Select(b=>b.Id).Distinct(StringComparer.Ordinal).Count()!=request.Books.Length)
            throw new InvalidDataException("ARCHIVED_QUOTE_SOURCE");
        EerInput input;
        using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        var source=new EerEvidence(input){MarketTimeFx=true};
        var tape=new EerProtectionTape(tapePath);
        var markets=input.Markets.ToDictionary(x=>x.Market.Name,StringComparer.Ordinal);
        var reports=new List<object>();
        foreach(var book in request.Books)
        {
            if(book.Stress is not (0m or .5m or 1m)||book.Episodes.Select(e=>e.PositionId).Distinct(StringComparer.Ordinal).Count()!=book.Episodes.Length)
                throw new InvalidDataException("ARCHIVED_QUOTE_BOOK");
            var endpoints=new Dictionary<(string Kind,string Symbol),QuoteEndpointStats>();
            var cohorts=new Dictionary<(string Family,string Cohort),QuoteEpisodeStats>();
            foreach(var e in book.Episodes)
            {
                if(!markets.TryGetValue(e.Symbol,out var market)||e.Units<=0m||e.OpenAt<input.Start||e.CloseAt<e.OpenAt||e.CloseAt>=input.End||
                    e.DecisionAt is long decision&&(decision<input.Start||decision>e.OpenAt))
                    throw new InvalidDataException("ARCHIVED_QUOTE_EPISODE_BINDING");
                bool allKnown=true,anyZero=false;
                foreach(var (kind,clock) in new (string,long?)[]{("ADMISSION",e.DecisionAt),("OPEN_FILL",e.OpenAt),("TERMINAL_CLOSE",e.CloseAt)})
                {
                    var key=(kind,e.Symbol);
                    if(!endpoints.TryGetValue(key,out var stats))endpoints.Add(key,stats=new());
                    stats.Points++;
                    if(clock is not long at){allKnown=false;continue;}
                    var grid=source.At(e.Symbol,at);if(grid is not null&&!Fresh(grid,at,30_000L))grid=null;
                    var raw=tape.QuoteAt(e.Symbol,at);if(raw is not null&&!Fresh(raw,at,30_000L))raw=null;
                    if(grid is not null)stats.GridKnown++;
                    if(raw is not null)stats.TickKnown++;
                    bool conflict=grid is not null&&raw is not null&&
                        (grid.BidAt==raw.BidAt&&grid.Bid!=raw.Bid||grid.AskAt==raw.AskAt&&grid.Ask!=raw.Ask);
                    if(conflict)stats.ConflictingSameSideClock++;
                    string? asset=market.Market.DatedDevelopment?.Contract.QuoteAsset;
                    decimal? DebitEquivalent(SourceQuote quote,bool useTick)
                    {
                        if(asset is null)return null;
                        // This is the native stress formula in debit-EUR units,
                        // not an assertion of the booked fill or a substitute cost.
                        if(quote.Ask==quote.Bid||book.Stress==0m)return 0m;
                        var fx=source.ConversionAt(asset,at,false,useTick?tape:null);
                        return fx is null?null:(quote.Ask-quote.Bid)*book.Stress*e.Units*fx.DebitToEur;
                    }
                    if(grid is not null&&raw is not null)
                    {
                        if(grid.Ask==grid.Bid&&raw.Ask>raw.Bid)
                        {
                            stats.GridZeroTickPositive++;
                            if(!conflict&&DebitEquivalent(raw,true) is decimal alternate)
                            {stats.MonetaryGridZeroTickPositive++;stats.GridZeroTickPositiveAlternateDebitEquivalentEur+=alternate;}
                        }
                        if(grid.Ask>grid.Bid&&raw.Ask==raw.Bid)stats.GridPositiveTickZero++;
                    }
                    // Between() stops before the grid clock; the main frame
                    // uses grid quotes. The actual ledger fill is not rebuilt.
                    bool useTick=kind!="ADMISSION"&&at%EurStep!=EurOffset;
                    var preferred=useTick?raw:grid;
                    if(preferred is null||conflict){allKnown=false;continue;}
                    stats.PreferredKnown++;
                    if(preferred.Ask==preferred.Bid)
                    {
                        anyZero=true;stats.PreferredZero++;
                        if(preferred.BidAt==preferred.AskAt)stats.PreferredZeroEqualClock++;
                        else stats.PreferredZeroDifferentClock++;
                    }
                    if(DebitEquivalent(preferred,useTick) is decimal amount)
                    {stats.MonetaryPreferred++;stats.PreferredSlippageDebitEquivalentEur+=amount;}
                }
                var cohort=(e.Family,anyZero?"OBSERVED_ZERO_AT_ONE_OR_MORE_ENDPOINTS":allKnown?"ALL_ENDPOINTS_POSITIVE":"INCOMPLETE_OR_CONFLICTING_ENDPOINTS");
                if(!cohorts.TryGetValue(cohort,out var counts))cohorts.Add(cohort,counts=new());
                counts.Add(e);
            }
            reports.Add(new{book.Id,book.Stress,BookedSpreadEur=book.SpreadEur,BookedSlippageEur=book.SlippageEur,
                Episodes=book.Episodes.Length,EndpointEvidence=endpoints.OrderBy(x=>x.Key.Kind).ThenBy(x=>x.Key.Symbol)
                    .Select(x=>new{x.Key.Kind,x.Key.Symbol,Metrics=x.Value.Report()}),
                EconomicCohorts=cohorts.OrderBy(x=>x.Key.Family).ThenBy(x=>x.Key.Cohort)
                    .Select(x=>new{x.Key.Family,x.Key.Cohort,Metrics=x.Value.Report()})});
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{request.Study,SourceSha256=sourceHash,
            ProtectionSha256=ProtectionFingerprint(tapePath),Reports=reports,Scope="AUTHENTIC_GRID_AND_RAW_TICK_ENDPOINTS; NO VALUATION_PREFIX AS EXECUTION; NO RECONSTRUCTED_FILL_OR_NET",
            DebitEquivalentIsNotBookedSlippage=true,UnknownCostsInvented=false,ExecutableZeroSpreadCertified=false,
            OriginalBooksModified=false,Orders=0,CloudActivated=false,IndependentConfirmation=false},Json));
        return 0;
    }
}
