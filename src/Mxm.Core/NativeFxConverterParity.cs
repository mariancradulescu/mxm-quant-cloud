namespace Mxm.Core;

// Native AssetConverter answers are distinct from timestamped raw BID/ASK
// witnesses. A matching number cannot prove broker path, fees or executable
// liquidity. A missing/invalid answer cannot turn into a zero conversion.
public sealed record NativeFxConversionComparison(string Asset,long DecisionAt,long ObservedBefore,long ObservedAfter,
    string Status,decimal? NativeCredit,decimal? NativeSignedDebit,decimal? NativeReverseDebit,
    decimal? RawCredit,decimal? RawDebit,decimal? CreditDifferenceBps,decimal? SignedDebitDifferenceBps,
    decimal? ReverseDebitDifferenceBps,int RawLegs,bool SameClock)
{
    public bool HistoricalAuthorityCertified=>false;
    public bool NativeRateUsedForMoney=>false;
}
public static class NativeFxConverterParity
{
    static decimal? Positive(double value)
    {
        if(!double.IsFinite(value)||value<=0d)return null;
        try{decimal x=(decimal)value;return x>0m?x:null;}catch(OverflowException){return null;}
    }
    static decimal? Reciprocal(decimal? x)
    {
        if(x is null||x<=0m)return null;
        try{return 1m/x.Value;}catch(ArithmeticException){return null;}
    }
    static decimal? Difference(decimal? x,decimal? reference)
    {
        if(x is null||reference is null||reference<=0m)return null;
        try{return (x.Value/reference.Value-1m)*10000m;}catch(ArithmeticException){return null;}
    }
    public static NativeFxConversionComparison Compare(string asset,long at,long before,long after,
        double forwardPositive,double forwardNegative,double reversePositive,NativeOriginalFxRate? raw)
    {
        bool clock=at>0&&before==at&&after==at;
        decimal? credit=Positive(forwardPositive),signed=Positive(-forwardNegative),reverse=Reciprocal(Positive(reversePositive));
        bool validRaw=raw is not null&&raw.CreditToEur>0m&&raw.DebitToEur>=raw.CreditToEur&&
            raw.RouteSymbols is not null;
        decimal? b=validRaw?raw!.CreditToEur:null,a=validRaw?raw!.DebitToEur:null;
        string status=!clock?"CLOCK_CHANGED":!validRaw?"NO_RAW_ROUTE":
            credit is null||signed is null||reverse is null?"NATIVE_DIRECTION_UNAVAILABLE":"CONDITIONAL_COMPARISON";
        return new(asset,at,before,after,status,credit,signed,reverse,b,a,
            clock?Difference(credit,b):null,clock?Difference(signed,a):null,clock?Difference(reverse,a):null,
            validRaw?(raw?.RouteSymbols?.Length??0):0,clock);
    }
}
