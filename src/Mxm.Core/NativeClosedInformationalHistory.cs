namespace Mxm.Core;

// Native closed-bar information can contain documented session breaks. Keep
// authentic gaps; a learner must refuse transitions across them, not erase the
// entire symbol. The last mutable/unconfirmed bar is always excluded.
public static class NativeClosedInformationalHistory
{
    public static NativeClosedMarketBar[] Read(long at,int count,Func<int,long> openAt,
        Func<int,NativeClosedMarketBar> read,int maximumBars)
    {
        if(at<=0||count<0||maximumBars<=0)throw new ArgumentException("INFORMATIONAL_NATIVE_HISTORY_ARGUMENT");
        var result=new List<NativeClosedMarketBar>();
        for(int i=Math.Max(0,count-maximumBars-1);i<count-1;i++)
        {
            var b=read(i);long successor=openAt(i+1);
            if(b.OpenAt!=openAt(i)||b.OpenAt<0||b.OpenAt>=b.CloseAt||b.CloseAt>=at||
                b.CloseAt>successor||successor>=at||b.Low<=0m||b.Low>Math.Min(b.Open,b.Close)||
                b.High<Math.Max(b.Open,b.Close)||b.TickVolume<0)continue;
            result.Add(b);
        }
        return result.ToArray();
    }
}
