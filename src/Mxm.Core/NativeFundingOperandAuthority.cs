namespace Mxm.Core;

// A reference BID and an executable BID/ASK pair are distinct authorities.
// Only a synchronous contradictory ASK disproves this BID observation.
public static class NativeFundingOperandAuthority
{
    public static bool NeedsBid(int? calculationType)=>calculationType==1;
    public static decimal? FreshBid(long charge,long maximumAge,decimal? bid,long bidAt,bool complete,
        decimal? ask=null,long askAt=-1)
        =>FreshTradeSide(charge,maximumAge,1,bid,bidAt,complete,ask,askAt);

    // Price authority for the actual Held trade side, not a paired mark,
    // a funding estimate or an executable settlement.
    public static decimal? FreshTradeSide(long at,long maximumAge,int heldSide,decimal? price,long observedAt,
        bool complete,decimal? opposite=null,long oppositeAt=-1)
    {
        if(heldSide is not (1 or -1)||at<=0||maximumAge<0||price is not >0m||observedAt<=0||observedAt>at||
            at-observedAt>maximumAge||!complete)return null;
        return oppositeAt==observedAt&&opposite is decimal other&&heldSide*(price.Value-other)>0m?null:price;
    }
}
