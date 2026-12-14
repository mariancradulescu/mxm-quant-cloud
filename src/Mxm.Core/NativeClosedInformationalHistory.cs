namespace Mxm.Core;

// Native closed-bar information can contain documented session breaks. Keep
// authentic gaps; a learner must refuse transitions across them, not erase the
// entire symbol. The last mutable/unconfirmed bar is always excluded.
public static class NativeClosedInformationalHistory
{
    // A rotating acquisition budget is independent of quote/cost eligibility
    // and of whether a previously fitted price model is still cached.
    public static string[] NextAcquisitionBatch(string[] symbols,int budget,ref int cursor)
    {
        if(budget<=0)throw new ArgumentOutOfRangeException(nameof(budget));
        if(symbols.Length==0){cursor=0;return Array.Empty<string>();}
        int start=cursor<0?0:cursor%symbols.Length;
        int count=Math.Min(budget,symbols.Length);
        var batch=Enumerable.Range(0,count).Select(i=>symbols[(int)(((long)start+i)%symbols.Length)]).ToArray();
        cursor=(int)(((long)start+count)%symbols.Length);
        return batch;
    }
    public static NativeClosedMarketBar[] Read(long at,int count,Func<int,long> openAt,
        Func<int,NativeClosedMarketBar> read,int maximumBars)=>ReadWitnessed(at,count,openAt,read,maximumBars).Select(x=>x.Bar).ToArray();
    public static NativeWitnessedBar[] ReadWitnessed(long at,int count,Func<int,long> openAt,
        Func<int,NativeClosedMarketBar> read,int maximumBars)
    {
        if(at<=0||count<0||maximumBars<=0)throw new ArgumentException("INFORMATIONAL_NATIVE_HISTORY_ARGUMENT");
        var result=new List<NativeWitnessedBar>();
        for(int i=Math.Max(0,count-maximumBars-1);i<count-1;i++)
        {
            var b=read(i);long successor=openAt(i+1);
            if(b.OpenAt!=openAt(i)||b.OpenAt<0||b.OpenAt>=b.CloseAt||b.CloseAt>=at||
                b.CloseAt>successor||successor>=at||b.Low<=0m||b.Low>Math.Min(b.Open,b.Close)||
                b.High<Math.Max(b.Open,b.Close)||b.TickVolume<0)continue;
            result.Add(new(b,successor));
        }
        return result.ToArray();
    }
}

// The successor clock witnesses closure. It is not a quote or fill.
public sealed record NativeWitnessedBar(NativeClosedMarketBar Bar,long SuccessorAt);
public sealed record NativeTimeframeSourceSeries(string Symbol,NativeBarTimeframe Timeframe,NativeWitnessedBar[] Bars);
