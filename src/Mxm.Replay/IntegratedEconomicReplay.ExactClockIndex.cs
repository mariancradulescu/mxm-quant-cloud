using System.Diagnostics;

internal static partial class IntegratedEconomicReplay
{
    // Immutable input arrays are already owned by the source. Do not
    // duplicate every timestamp in a resident Dictionary when exact lookup
    // suffices. A one-entry cache preserves repeated same-clock lookup speed.
    sealed class ExactClockIndex<T> where T:class
    {
        readonly T[]? sorted;
        readonly Dictionary<long,T>? legacy;
        readonly Func<T,long> key;
        long lastClock; bool hasLast; T? lastValue;
        public int Count=>sorted?.Length??legacy!.Count;
        public bool ReusesInput {get;}
        public ExactClockIndex(T[] values,Func<T,long> key,bool compact)
        {
            this.key=key;
            if(!compact){legacy=values.ToDictionary(key);return;}
            bool ordered=true;
            for(int i=1;i<values.Length;i++)if(key(values[i-1])>=key(values[i])){ordered=false;break;}
            sorted=ordered?values:values.OrderBy(key).ToArray();ReusesInput=ordered;
            for(int i=1;i<sorted.Length;i++)if(key(sorted[i-1])==key(sorted[i]))
                throw new ArgumentException("EXACT_CLOCK_DUPLICATE_TIMESTAMP");
        }
        public T? At(long at)
        {
            if(legacy is not null)return legacy.GetValueOrDefault(at);
            if(hasLast&&lastClock==at)return lastValue;
            int lo=0,hi=sorted!.Length;
            while(lo<hi)
            {
                int mid=lo+(hi-lo)/2;
                if(key(sorted[mid])<at)lo=mid+1;else hi=mid;
            }
            lastValue=lo<sorted.Length&&key(sorted[lo])==at?sorted[lo]:null;
            lastClock=at;hasLast=true;return lastValue;
        }
    }
    sealed record ExactClockFixture(long At,decimal Value);
    public static int RunExactClockIndexParity()
    {
        const int n=500_000;
        var records=Enumerable.Range(0,n).Select(i=>new ExactClockFixture(300_000L*i+15_000L,i*.01m)).ToArray();
        Func<ExactClockFixture,long> selector=x=>x.At;
        // Warm both paths before allocation measurement.
        _=new ExactClockIndex<ExactClockFixture>(records.Take(8).ToArray(),selector,false);
        _=new ExactClockIndex<ExactClockFixture>(records.Take(8).ToArray(),selector,true);
        var watch=Stopwatch.StartNew();long before=GC.GetAllocatedBytesForCurrentThread();
        var old=new ExactClockIndex<ExactClockFixture>(records,selector,false);
        long oldBytes=GC.GetAllocatedBytesForCurrentThread()-before;double oldBuild=watch.Elapsed.TotalMilliseconds;
        watch.Restart();before=GC.GetAllocatedBytesForCurrentThread();
        var compact=new ExactClockIndex<ExactClockFixture>(records,selector,true);
        long compactBytes=GC.GetAllocatedBytesForCurrentThread()-before;double compactBuild=watch.Elapsed.TotalMilliseconds;
        long[] queries=Enumerable.Range(0,200_000).Select(i=>
            records[(int)((7919L*i)%n)].At+(i%4==0?1L:0L)).ToArray();
        watch.Restart();decimal oldSum=0m;
        foreach(long t in queries){oldSum+=old.At(t)?.Value??0m;oldSum+=old.At(t)?.Value??0m;}
        double oldQuery=watch.Elapsed.TotalMilliseconds;
        watch.Restart();decimal compactSum=0m;
        foreach(long t in queries){compactSum+=compact.At(t)?.Value??0m;compactSum+=compact.At(t)?.Value??0m;}
        double compactQuery=watch.Elapsed.TotalMilliseconds;
        foreach(long t in queries)if(!ReferenceEquals(old.At(t),compact.At(t)))throw new InvalidDataException("EXACT_CLOCK_QUERY_PARITY");
        var unordered=new[]{records[3],records[1],records[2]};
        var sorted=new ExactClockIndex<ExactClockFixture>(unordered,selector,true);
        if(!ReferenceEquals(sorted.At(records[1].At),records[1])||sorted.At(records[1].At+1)!=null||
            sorted.At(long.MaxValue)!=null||sorted.At(long.MinValue)!=null||!compact.ReusesInput||sorted.ReusesInput||oldSum!=compactSum)
            throw new InvalidDataException("EXACT_CLOCK_BOUNDARY_PARITY");
        bool rejected=false;
        try{_=new ExactClockIndex<ExactClockFixture>(new[]{records[1],records[1]},selector,true);}
        catch(ArgumentException){rejected=true;}
        if(!rejected)throw new InvalidDataException("EXACT_CLOCK_DUPLICATE_PARITY");
        Console.WriteLine("MXM_EXACT_CLOCK_INDEX_PARITY "+System.Text.Json.JsonSerializer.Serialize(new {
            Rows=n,Queries=queries.Length*2,OldBuildAllocatedBytes=oldBytes,CompactBuildAllocatedBytes=compactBytes,
            OldBuildMilliseconds=oldBuild,CompactBuildMilliseconds=compactBuild,OldQueryMilliseconds=oldQuery,
            CompactQueryMilliseconds=compactQuery,InputArrayReused=compact.ReusesInput,ExactParity=true}));
        return 0;
    }
}
