namespace Mxm.Core;

// A reference BID and an executable BID/ASK pair are distinct authorities.
// Only a synchronous contradictory ASK disproves this BID observation.
public static class NativeFundingOperandAuthority
{
    public static bool NeedsBid(int? calculationType)=>calculationType==1;
    public static decimal? FreshBid(long charge,long maximumAge,decimal? bid,long bidAt,bool complete,
        decimal? ask=null,long askAt=-1)
    {
        if(charge<=0||maximumAge<0||bid is not >0m||bidAt<=0||bidAt>charge||
            charge-bidAt>maximumAge||!complete)return null;
        return askAt==bidAt&&ask is decimal a&&a<bid.Value?null:bid;
    }
}
