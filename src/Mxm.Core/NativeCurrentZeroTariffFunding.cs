using System.Security.Cryptography;
using System.Text.Json;
namespace Mxm.Core;

// Conditional current-tariff experiment only. Both possible account modes
// must have explicit zero rates. No charge calendar, future FX or historical
// tariff is invented. Rate constancy is an assumption, not an actual ceiling.
public static class NativeCurrentZeroTariffFunding
{
    static string Hash(object x)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(x))).ToLowerInvariant();
    public static Ucp1MarketFrame Attach(Ucp1MarketFrame market,NativeRecoverySnapshot account,long at,decimal? administrativeCharge)
    {
        var c=market.Contract;
        if(market.NativeCurrentFundingScenarioId is not null||administrativeCharge!=0m||account.Currency!="EUR"||
            string.IsNullOrWhiteSpace(account.AccountBinding)||account.At>at||at<=0||market.Quote.At!=at||
            c.ObservedAtUtcMs!=at||c.OriginalBrokerAuthenticated||c.Symbol!=market.Symbol||
            c.SwapCalculationType is not (0 or 1 or 2)||c.MinimumUnits<=0m||
            account.Positions.Any(p=>string.IsNullOrWhiteSpace(p.Id))||
            account.Positions.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=account.Positions.Length)return market;
        string scenario=Hash(new{Domain="NATIVE_FIXED_CURRENT_ZERO_TARIFFS_NOT_ACTUAL_FUTURE_DEBIT",account.AccountBinding,At=at});
        var existing=market.FundingOffers??Array.Empty<NativeFundingOfferEvidence>();
        if(existing.Any(f=>f.ScenarioId==scenario||f.CurrentZeroTariffScenario))return market;
        const long span=14_400_000L;
        var offers=new List<NativeFundingOfferEvidence>();
        void Add(int side,decimal units,string? position,long opened)
        {
            if(side is not (-1 or 1)||units<=0m||opened<=0||opened>at||
                (side>0?c.LongSwap:c.ShortSwap)!=0m)return;
            string evidence=Hash(new{scenario,Contract=c,AdministrativeCharge=administrativeCharge,side,units,position,opened,At=at,Through=at+span});
            offers.Add(new(c.Symbol,side,units,at,at,at+300_000L,at+span,0m,evidence)
            {ScenarioId=scenario,PositionId=position,EconomicOpenedAt=opened,CoveredFromExclusive=at,
             ConditionalSignedEur=0m,CurrentZeroTariffScenario=true});
        }
        foreach(int side in new[]{1,-1})Add(side,c.MinimumUnits,null,at);
        foreach(var p in account.Positions.Where(p=>p.Symbol==market.Symbol))Add(p.Side,p.Units,p.Id,p.EntryAt);
        return offers.Count==0?market:market with {FundingOffers=existing.Concat(offers).ToArray(),NativeCurrentFundingScenarioId=scenario};
    }
}
