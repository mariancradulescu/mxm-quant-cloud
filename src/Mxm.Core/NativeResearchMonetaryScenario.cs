namespace Mxm.Core;

// A declared counterfactual tariff, never a dated broker-tariff certificate.
// The caller retains the immutable source and its actual acquisition timestamp.
public sealed record NativeResearchMonetaryScenario(string RegistrationSha256,string SourceSha256,
    long DeclaredAt,long From,long Until,NativeObservedContractTerms CapturedContract)
{
    public const string Domain="DECLARED_CURRENT_TERMS_MODEL_REPLAY";
    public void Validate(long at,decimal units)
    {
        if(RegistrationSha256.Length!=64||SourceSha256.Length!=64||
           !RegistrationSha256.All(Uri.IsHexDigit)||!SourceSha256.All(Uri.IsHexDigit)||
           DeclaredAt<CapturedContract.ObservedAtUtcMs||From<=0||Until<=From||at<From||at>=Until||
           CapturedContract.HistoricalTariffContinuityCertified)
            throw new ArgumentException("RESEARCH_MONETARY_SCENARIO_SCOPE");
        NativeBrokerContractCosts.Validate(CapturedContract,units);
    }
}
// A dated charge-clock monetary observation; a projected rate is a different authority.
public sealed record NativeResearchRolloverObservation(long At,NativeObservedRolloverQuote Quote);

public static partial class NativeBrokerContractCosts
{
    public static NativeCostAttribution DeclaredResearchQuote(NativeResearchMonetaryScenario scenario,NativeMarketCostContext quote)
    {
        scenario.Validate(quote.AtUtcMs,quote.Units);
        return QuoteBothDirections(scenario.CapturedContract,quote) with
        {EvidenceLevel=NativeResearchMonetaryScenario.Domain,HistoricalExecutionCertified=false};
    }
    public static long[]? DeclaredResearchSwapClocks(NativeResearchMonetaryScenario scenario,long from,long through,
        int side,decimal units,bool? accountSwapFree,long opened)
    {
        scenario.Validate(from,units);
        if(through<from||through>=scenario.Until||opened<=0||opened>from||side is not (1 or -1))
            throw new ArgumentException("RESEARCH_SWAP_WINDOW");
        if(accountSwapFree is not false)return null;
        return ConditionalSwapChargeClocks(scenario.CapturedContract,from,through,side,opened);
    }
    public static decimal? DeclaredResearchAccruedSwapEur(NativeResearchMonetaryScenario scenario,long from,long through,
        int side,decimal units,bool? accountSwapFree,int? accountType,int? moneyDigits,int? priceDigits,
        Func<long,NativeResearchRolloverObservation?> observedAt,long opened)
        =>DeclaredResearchSwapEur(scenario,from,through,side,units,accountSwapFree,accountType,moneyDigits,priceDigits,
            charge=>observedAt(charge) is {} observation&&observation.At==charge
                ?observation.Quote:new NativeObservedRolloverQuote(null,null),opened);

    public static decimal? DeclaredResearchProjectedSwapEur(NativeResearchMonetaryScenario scenario,long from,long through,
        int side,decimal units,bool? accountSwapFree,int? accountType,int? moneyDigits,int? priceDigits,
        Func<long,NativeObservedRolloverQuote> projectedAt,long opened)
        =>DeclaredResearchSwapEur(scenario,from,through,side,units,accountSwapFree,accountType,moneyDigits,priceDigits,
            projectedAt,opened);

    // Preserved for earlier registered experiments. New consumers distinguish
    // projected cost estimates from observed charge-clock accruals explicitly.
    public static decimal? DeclaredResearchSwapEur(NativeResearchMonetaryScenario scenario,long from,long through,
        int side,decimal units,bool? accountSwapFree,int? accountType,int? moneyDigits,int? priceDigits,
        Func<long,NativeObservedRolloverQuote> quoteAt,long opened)
    {
        var clocks=DeclaredResearchSwapClocks(scenario,from,through,side,units,accountSwapFree,opened);
        if(clocks is null)return null;
        decimal total=0m;
        foreach(long charge in clocks)
        {
            if(accountType is not (0 or 1)||moneyDigits is not (>=0 and <=18))return null;
            var quote=quoteAt(charge);
            if(quote.QuoteToEur is not {CreditToEur:>0m,DebitToEur:>0m} fx||fx.DebitToEur<fx.CreditToEur)return null;
            decimal? amount=ConditionalRawSwap(scenario.CapturedContract,charge,side,units,quote.Bid,priceDigits);
            if(amount is null)return null;
            total+=decimal.Round(amount.Value*(amount.Value>=0m?fx.CreditToEur:fx.DebitToEur),
                moneyDigits.Value,MidpointRounding.AwayFromZero);
        }
        return total;
    }
}
