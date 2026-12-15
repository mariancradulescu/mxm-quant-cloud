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
    // A clock-derived working set, not a permanent universe cap or a
    // spread-ranked portfolio. For a stable inventory, consecutive epochs
    // cover every additional symbol. No local cursor survives a restart.
    public static string[] InventoryWorkingSet(IEnumerable<string> inventory,IEnumerable<string> retained,
        long at,long residenceMs,int acquisitionBudget)
    {
        if(at<0||residenceMs<=0||acquisitionBudget<=0)throw new ArgumentException("INFORMATION_INVENTORY_ARGUMENT");
        var keep=retained.ToHashSet(StringComparer.Ordinal);
        var names=inventory.Where(n=>!string.IsNullOrWhiteSpace(n)&&!keep.Contains(n))
            .Distinct(StringComparer.Ordinal).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
        if(names.Length==0)return Array.Empty<string>();
        int count=Math.Min(acquisitionBudget,names.Length);
        long epoch=at/residenceMs;
        int start=(int)((epoch%names.Length*count)%names.Length);
        return Enumerable.Range(0,count).Select(i=>names[(int)(((long)start+i)%names.Length)]).ToArray();
    }
    public static NativeClosedMarketBar[] Read(long at,int count,Func<int,long> openAt,
        Func<int,NativeClosedMarketBar> read,int maximumBars)=>ReadWitnessed(at,count,openAt,read,maximumBars).Select(x=>x.Bar).ToArray();
    internal static int EligiblePrefix(long at,int count,Func<int,long> openAt)
    {
        if(count==0||openAt(count-1)<at)return count;
        int lo=0,hi=count;
        while(lo<hi){int m=lo+(hi-lo)/2;if(openAt(m)<at)lo=m+1;else hi=m;}
        return lo;
    }
    public static NativeWitnessedBar[] ReadWitnessed(long at,int count,Func<int,long> openAt,
        Func<int,NativeClosedMarketBar> read,int maximumBars)
    {
        if(at<=0||count<0||maximumBars<=0)throw new ArgumentException("INFORMATIONAL_NATIVE_HISTORY_ARGUMENT");
        var result=new List<NativeWitnessedBar>();
        // Cap the causally visible prefix, not future collection length.
        int prefix=EligiblePrefix(at,count,openAt);
        for(int i=Math.Max(0,prefix-maximumBars-1);i<prefix-1;i++)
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

// One volatile cache per lane, keyed by actually eligible successor prefix.
public sealed class NativeInformationalLaneCache
{
    long lastAt=-1,lastOpen=-1;
    int count=-1,eligible=-1,depth=-1;
    NativeWitnessedBar[]? snapshot;
    public void Invalidate()=>snapshot=null;
    public NativeWitnessedBar[] Read(long at,int n,Func<int,long> openAt,Func<int,NativeClosedMarketBar> read,int maximumBars)
    {
        if(at<=0||n<0||maximumBars<=0)throw new ArgumentException("INFORMATIONAL_CACHE_ARGUMENT");
        long newest=n==0?-1:openAt(n-1);
        int prefix=NativeClosedInformationalHistory.EligiblePrefix(at,n,openAt);
        if(snapshot is null||at<lastAt||n!=count||newest!=lastOpen||prefix!=eligible||depth!=maximumBars)
            snapshot=NativeClosedInformationalHistory.ReadWitnessed(at,n,openAt,read,maximumBars);
        lastAt=at;count=n;lastOpen=newest;eligible=prefix;depth=maximumBars;
        return snapshot;
    }
}
