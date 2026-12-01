namespace Mxm.Core;

// Equal scheduled budget: one witnessed M5 decision phase per symbol/hour.
// Stable rotation is determined before outcomes, never by P/L or admission.
internal static class NativeOpportunityObservationClock
{
    internal const long Step=300_000L,Hour=3_600_000L,Day=86_400_000L,Offset=15_000L;
    internal static int Phase(string symbol,long hour)
    {
        if(string.IsNullOrWhiteSpace(symbol)||hour<0||hour%Hour!=0)throw new ArgumentException("OBSERVATION_CLOCK_INPUT");
        uint hash=2166136261u;
        foreach(char ch in symbol)hash=unchecked((hash^(uint)ch)*16777619u);
        return (int)((hash%12+hour/Hour+hour/Day)%12);
    }
    internal static bool IsScheduled(string symbol,long at)
    {
        if(at<Offset||at%Step!=Offset)return false;
        long hour=at/Hour*Hour;
        return at==hour+Phase(symbol,hour)*Step+Offset;
    }
}
