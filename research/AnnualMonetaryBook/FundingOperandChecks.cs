using Mxm.Core;
internal static partial class Program
{
    static void VerifyFundingOperandAuthority()
    {
        Check(NativeFundingOperandAuthority.FreshBid(100,30,102m,99,true,100m,1)==102m,
            "UNSYNCHRONIZED_STALE_ASK_CANNOT_INVALIDATE_FIXING_BID");
        Check(NativeFundingOperandAuthority.FreshBid(100,30,102m,99,true,100m,99) is null,
            "SYNCHRONOUS_CROSSED_OBSERVATION_IS_REJECTED");
        Check(NativeFundingOperandAuthority.FreshBid(100,30,102m,101,true) is null&&
            NativeFundingOperandAuthority.FreshBid(100,30,102m,69,true) is null&&
            NativeFundingOperandAuthority.FreshBid(100,30,102m,99,false) is null,"BID_FUTURE_AGE_AND_COVERAGE_REMAIN_REQUIRED");
        Check(!NativeFundingOperandAuthority.NeedsBid(0)&&!NativeFundingOperandAuthority.NeedsBid(2)&&
            NativeFundingOperandAuthority.NeedsBid(1),"BID_DEPENDENCY_IS_FORMULA_SPECIFIC");
        Console.WriteLine("FUNDING_FORMULA_OPERANDS_AND_SYNCHRONOUS_QUOTE_AUTHORITY_PASS");
    }
}
