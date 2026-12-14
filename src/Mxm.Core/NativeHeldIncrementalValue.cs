namespace Mxm.Core;

// Constant current quote FX, liquidation slippage and same-volume exit fee.
// This is an incremental conditional price projection, not expected future
// settlement. Current entry fees and paid financing are sunk. Same modeled
// exit fee on both sides cancels; unknown future fee/credit is not imputed.
public sealed record NativeHeldHorizonValue(string Resolution,long Through,int Samples,int Days,
    decimal ConditionalPriceLowerEur,decimal ConditionalOptimisticPriceUpperEur,decimal? FundingDebitCeilingEur)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? OperationalFundingScenarioId {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeOperationalFundingAuthority? OperationalFundingAuthority {get;init;}
    public decimal? LowerAfterCeilingEur=>FundingDebitCeilingEur is decimal cap?ConditionalPriceLowerEur-cap:null;
}

public static class NativeHeldIncrementalValue
{
    public static decimal IncrementalConverted(decimal currentQuotePnl,decimal movementQuote,decimal credit,decimal debit)
    {
        if(credit<=0m||debit<credit)throw new ArgumentException("HELD_INCREMENTAL_FX");
        decimal C(decimal x)=>x*(x>=0m?credit:debit);
        return C(currentQuotePnl+movementQuote)-C(currentQuotePnl);
    }
    // A conservative funding ceiling is not a known actual charge. Never
    // authorize CLOSE merely because that ceiling makes a lower bound negative.
    // Unknown funding does not erase adverse/positive price evidence.
    public static string Decision(IEnumerable<NativeHeldHorizonValue> evidence,long at)
    {
        var rows=evidence.Where(v=>v.Through<at&&v.Samples>0&&v.Days>0).ToArray();
        if(rows.Length==0)return "NO_PRICE_SUPPORT";
        if(rows.All(v=>!v.FundingDebitCeilingEur.HasValue))return "NO_FUNDED_SUPPORT";
        return rows.All(v=>v.ConditionalOptimisticPriceUpperEur<0m)?
            "CLOSE_NEGATIVE_OPTIMISTIC_PRICE_UPPER":"HOLD_NOT_DOMINATED";
    }
}
