using Mxm.Core;
internal static partial class Program
{
    record CurrencyPair(string Symbol,string BaseAsset,string QuoteAsset,string SourceSha256,long MetadataAcquiredAt);
    record DirectAuthority(string Symbol,long At,long? BidAt,long? AskAt,long? BidAgeMs,long? AskAgeMs,
        bool BidValueKnown,bool AskValueKnown,bool BidCoverage,bool AskCoverage,bool BidResponseAtDecisionCovered,bool AskResponseAtDecisionCovered,string[] Causes);
    record MonetaryAuthority(string Symbol,long At,LedgerQuote? Quote,string[] Causes,DirectAuthority Direct,
        string? QuoteAsset,string[] QuoteFxRoute,string[] CommissionUsdRoute,string[] MinimumCommissionRoute)
    {
        public object Public()=>new{Symbol,At,Known=Quote is not null,Causes,Direct,QuoteAsset,QuoteFxRoute,CommissionUsdRoute,MinimumCommissionRoute};
    }
    sealed partial class EnvironmentData
    {
        public readonly CurrencyPair[] CurrencyGraph;
        long quoteClock=-1;
        readonly Dictionary<string,MonetaryAuthority> quoteCache=new(StringComparer.Ordinal);
        public void InvalidateQuoteCaches(){quoteClock=-1;quoteCache.Clear();}
        public DirectAuthority DirectAuthorityAt(string symbol,long at)
        {
            if(!Points.TryGetValue(symbol,out var p))return new(symbol,at,null,null,null,null,false,false,false,false,false,false,new[]{"DIRECT_SYMBOL_NOT_IN_CONSUMED_SOURCE"});
            var causes=new List<string>();
            if(p[0].Value is null)causes.Add(p[0].At<0?"DIRECT_BID_OBSERVATION_NOT_FOUND_IN_SCOPE":"DIRECT_BID_LATEST_GROUP_INVALID_OR_CONFLICTING");
            if(p[1].Value is null)causes.Add(p[1].At<0?"DIRECT_ASK_OBSERVATION_NOT_FOUND_IN_SCOPE":"DIRECT_ASK_LATEST_GROUP_INVALID_OR_CONFLICTING");
            if(p[0].At>at)causes.Add("DIRECT_BID_FUTURE");
            if(p[1].At>at)causes.Add("DIRECT_ASK_FUTURE");
            if(p[0].At>=0&&at-p[0].At>Age)causes.Add("DIRECT_BID_STALE");
            if(p[1].At>=0&&at-p[1].At>Age)causes.Add("DIRECT_ASK_STALE");
            if(p[0].Value is decimal b&&p[1].Value is decimal a&&b>a)causes.Add("DIRECT_CROSSED_BID_ASK");
            bool bc=p[0].At>=0&&p[0].At<=at&&Covered(symbol,0,p[0].At,at);
            bool ac=p[1].At>=0&&p[1].At<=at&&Covered(symbol,1,p[1].At,at);
            if(p[0].At>=0&&p[0].At<=at&&!bc)causes.Add("DIRECT_BID_RESPONSE_COVERAGE_INCOMPLETE");
            if(p[1].At>=0&&p[1].At<=at&&!ac)causes.Add("DIRECT_ASK_RESPONSE_COVERAGE_INCOMPLETE");
            return new(symbol,at,p[0].At>=0?p[0].At:null,p[1].At>=0?p[1].At:null,
                p[0].At>=0?at-p[0].At:null,p[1].At>=0?at-p[1].At:null,p[0].Value.HasValue,p[1].Value.HasValue,bc,ac,Covered(symbol,0,at,at),Covered(symbol,1,at,at),causes.ToArray());
        }
        public MonetaryAuthority DiagnoseQuote(string symbol,long at)
        {
            if(quoteClock!=at){quoteClock=at;quoteCache.Clear();}
            if(quoteCache.TryGetValue(symbol,out var known))return known;
            var direct=DirectAuthorityAt(symbol,at);var causes=new List<string>(direct.Causes);
            LedgerQuote? result=null;string? quoteAsset=null;NativeOriginalFxRate? fx=null,usd=null,minimum=null;
            if(!TermsBy.TryGetValue(symbol,out var captured))causes.Add("CONTRACT_NOT_IN_CONSUMED_SOURCE");
            else
            {
                var terms=captured.Terms;var c=terms.Contract;quoteAsset=c.QuoteAsset;
                if(captured.SourceAcquiredAt!=c.ObservedAtUtcMs)causes.Add("CONTRACT_CAPTURE_TIMESTAMP_MISMATCH");
                fx=Fx(c.QuoteAsset,at);usd=Fx("USD",at);
                minimum=c.MinimumCommissionAsset is string asset?Fx(asset,at):null;
                if(fx is null)causes.Add("QUOTE_ASSET_FX_UNAVAILABLE");
                decimal unitMargin=terms.Margin.Where(x=>x.Units>0).Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max();
                if(unitMargin<=0)causes.Add("CAPTURED_MARGIN_UNAVAILABLE");
                if(terms.TradingMode!=0)causes.Add("CAPTURED_TRADING_MODE_NOT_FULL");
                if(causes.Count==0&&Direct(symbol,at) is {} q&&fx is not null)
                {
                    try{result=NativeBrokerContractCosts.DeclaredResearchQuote(Scenario(symbol),new(at,q.Bid,q.Ask,fx.CreditToEur,
                        fx.DebitToEur,usd?.DebitToEur??0,minimum?.DebitToEur,unitMargin*c.MinimumUnits,c.MinimumUnits,0)).Quote;}
                    catch(ArgumentException error)
                    {
                        causes.Add("COST_CONTRACT_ARGUMENT_REFUSED");
                        if(usd is null)causes.Add("COMMISSION_USD_FX_UNAVAILABLE");
                        if(c.MinimumCommissionAsset is not null&&minimum is null)causes.Add("MINIMUM_COMMISSION_ASSET_FX_UNAVAILABLE");
                        if(error.Message.All(x=>char.IsAsciiLetterUpper(x)||char.IsDigit(x)||x=='_'))causes.Add(error.Message);
                    }
                }
            }
            var value=new MonetaryAuthority(symbol,at,result,causes.Distinct(StringComparer.Ordinal).ToArray(),direct,quoteAsset,
                fx?.RouteSymbols??Array.Empty<string>(),usd?.RouteSymbols??Array.Empty<string>(),minimum?.RouteSymbols??Array.Empty<string>());
            quoteCache.Add(symbol,value);return value;
        }
    }
}
