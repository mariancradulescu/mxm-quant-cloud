namespace Mxm.Core;

// Internal normalized record from verified original account Open API packet.
// The protected decoder is responsible for authenticating packet provenance.
// The hash here identifies that original packet and row, not a signature.
public sealed record NativeOfficialDealMoneyRow(string AccountBinding,string DealId,string OrderId,string PositionId,
    string Symbol,int Side,decimal Units,long At,long KnownAt,string Status,decimal? ExecutionPrice,
    long? CommissionRaw,int? DealMoneyDigits,bool HasCloseDetail,long? ClosedVolumeRaw,int? CloseMoneyDigits,
    long? GrossRaw,long? SwapRaw,long? CloseCommissionRaw,long? ConversionFeeRaw,
    bool QuoteIsDepositCurrency,string PacketEvidenceHash);
public sealed record NativeOfficialDealMoneyResult(BrokerDealEconomicEvidence? Witness,decimal? RealizedSwapEur,
    decimal? CloseDetailCommissionEur,string[] Reasons)
{
    public bool CompleteExecutionWitness=>Witness is not null;
    public bool FundingJournalCertified=>false;
    public bool BrokerLedgerRecoveryCertified=>false;
}
public static class NativeOfficialDealMoneyAdapter
{
    static bool HashValid(string s)=>s.Length==64&&s.All(Uri.IsHexDigit);
    static decimal? Amount(long? raw,int? digits)
    {
        if(raw is null||digits is null||digits<0||digits>12)return null;
        decimal denominator=1m;
        for(int i=0;i<digits;i++)denominator*=10m;
        return raw.Value/denominator;
    }
    // Never use the close detail's aggregate commission as a second debit.
    // Amounts in a confirmed EUR deposit account need no synthetic FX rate.
    // A positive signed charge, or absent nonstructural field, is unsupported.
    public static NativeOfficialDealMoneyResult Bind(NativeOfficialDealMoneyRow x,BrokerDealIdentity d,string account,long observedAt)
    {
        var reasons=new List<string>();
        if(string.IsNullOrWhiteSpace(account)||x.AccountBinding!=account||
            string.IsNullOrWhiteSpace(x.DealId)||string.IsNullOrWhiteSpace(x.OrderId)||string.IsNullOrWhiteSpace(x.PositionId)||
            string.IsNullOrWhiteSpace(x.Symbol)||x.DealId!=d.DealId||x.OrderId!=d.OrderId||x.PositionId!=d.PositionId||
            x.Symbol!=d.Symbol||x.Side!=d.Side||x.Units!=d.Units||x.At!=d.At||x.HasCloseDetail!=d.Closing||
            x.Side is not (-1 or 1)||x.Units<=0||x.At<=0||x.KnownAt<x.At||x.KnownAt>observedAt||
            x.Status is not ("FILLED" or "PARTIALLY_FILLED")||!HashValid(x.PacketEvidenceHash)||x.ExecutionPrice is null or <=0m)
            reasons.Add("DEAL_IDENTITY_OR_EXECUTION_EVIDENCE_UNSUPPORTED");
        decimal? comm=Amount(x.CommissionRaw,x.DealMoneyDigits);
        if(comm is null or >0m)reasons.Add("DEAL_COMMISSION_AMOUNT_OR_DEBIT_SIGN_UNKNOWN");
        decimal? gross=d.Closing?Amount(x.GrossRaw,x.CloseMoneyDigits):0m;
        decimal? swap=d.Closing?Amount(x.SwapRaw,x.CloseMoneyDigits):null;
        decimal? totalCommission=d.Closing?Amount(x.CloseCommissionRaw,x.CloseMoneyDigits):null;
        if(d.Closing&&(x.ClosedVolumeRaw is not long raw||raw/100m!=x.Units||gross is null||
            swap is null||totalCommission is null))reasons.Add("CLOSE_DETAIL_VOLUME_OR_MONEY_UNKNOWN");
        // When an actual conversion fee is supplied it takes precedence;
        // zero is structural only on a verified quote/deposit currency match.
        decimal? conv=x.ConversionFeeRaw.HasValue?Amount(x.ConversionFeeRaw,x.CloseMoneyDigits):
            x.QuoteIsDepositCurrency?0m:null;
        if(conv is null or >0m)reasons.Add("CONVERSION_FEE_AMOUNT_OR_DEBIT_SIGN_UNKNOWN");
        if(reasons.Count>0)return new(null,swap,totalCommission,reasons.ToArray());
        MonetaryLeg Leg(decimal v)=>new(v,"EUR",1m,x.At,x.PacketEvidenceHash);
        return new(new(x.ExecutionPrice,Leg(gross!.Value),Leg(-comm!.Value),Leg(-conv!.Value),x.KnownAt,x.PacketEvidenceHash),
            swap,totalCommission,Array.Empty<string>());
    }
}
