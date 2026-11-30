using System.Diagnostics;

internal static partial class IntegratedEconomicReplay
{
    // Immutable input arrays are already owned by the source. Do not
    // duplicate every timestamp in a resident Dictionary when exact lookup
    // suffices. A one-entry cache preserves repeated same-clock lookup speed.
    sealed class ExactClockIndex<T> where T:class
    {
        static readonly List<ExactClockIndex<T>> capturedIndexes=new();
        static int capturedQueries;
        readonly List<long>? queryTrace;
        readonly T[]? sorted;
        readonly Dictionary<long,T>? legacy;
        readonly Func<T,long> key;
        long lastClock; bool hasLast; T? lastValue;
        readonly bool chronologicalCursor;
        int lastLowerBound;
        public int Count=>sorted?.Length??legacy!.Count;
        public bool ReusesInput {get;}
        public ExactClockIndex(T[] values,Func<T,long> key,bool compact,bool? cursor=null,bool capture=true)
        {
            this.key=key;chronologicalCursor=cursor??Environment.GetEnvironmentVariable("MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR")=="1";
            if(!compact){legacy=values.ToDictionary(key);return;}
            bool ordered=true;
            for(int i=1;i<values.Length;i++)if(key(values[i-1])>=key(values[i])){ordered=false;break;}
            sorted=ordered?values:values.OrderBy(key).ToArray();ReusesInput=ordered;
            for(int i=1;i<sorted.Length;i++)if(key(sorted[i-1])==key(sorted[i]))
                throw new ArgumentException("EXACT_CLOCK_DUPLICATE_TIMESTAMP");
            if(capture&&Environment.GetEnvironmentVariable("MXM_ECONOMIC_CAPTURE_CLOCK_TRACE")=="1")
            {queryTrace=new();capturedIndexes.Add(this);}
        }
        public T? At(long at)
        {
            if(queryTrace is not null&&capturedQueries<500_000){queryTrace.Add(at);capturedQueries++;}
            if(legacy is not null)return legacy.GetValueOrDefault(at);
            if(hasLast&&lastClock==at)return lastValue;
            int lo=0,hi=sorted!.Length;
            if(chronologicalCursor&&hasLast)
            {
                // Lower bound is monotone in the queried key. Usually the
                // next quote is either the same insertion point or its neighbor.
                // Unordered access retains exact bounded binary search.
                if(at>lastClock)
                {
                    lo=lastLowerBound;
                    if(lo<hi&&key(sorted[lo])<at)lo++;
                    if(lo==hi||key(sorted[lo])>=at)hi=lo;
                }
                else hi=Math.Min(hi,lastLowerBound+1);
            }
            while(lo<hi)
            {
                int mid=lo+(hi-lo)/2;
                if(key(sorted[mid])<at)lo=mid+1;else hi=mid;
            }
            lastValue=lo<sorted.Length&&key(sorted[lo])==at?sorted[lo]:null;
            lastLowerBound=lo;lastClock=at;hasLast=true;return lastValue;
        }
        public static object EconomicTraceBenchmark()
        {
            double binaryMs=0d,cursorMs=0d;long count=0;
            foreach(var original in capturedIndexes.Where(x=>x.queryTrace is {Count:>0}))
            {
                var binary=new ExactClockIndex<T>(original.sorted!,original.key,true,false,false);
                var cursor=new ExactClockIndex<T>(original.sorted!,original.key,true,true,false);
                var trace=original.queryTrace!;
                foreach(long at in trace)
                    if(!ReferenceEquals(binary.At(at),cursor.At(at)))throw new InvalidDataException("ECONOMIC_CLOCK_TRACE_PARITY");
                // Warmed actual query order, misses and repeated clocks. This
                // measures the indexed component, not an end-to-end speedup.
                double Measure(ExactClockIndex<T> index)
                {
                    var watch=Stopwatch.StartNew();foreach(long at in trace)_=index.At(at);
                    return watch.Elapsed.TotalMilliseconds;
                }
                binaryMs+=Measure(binary);cursorMs+=Measure(cursor);count+=trace.Count;
            }
            var report=new{Queries=count,Indexes=capturedIndexes.Count(x=>x.queryTrace is {Count:>0}),
                BinaryMilliseconds=binaryMs,CursorMilliseconds=cursorMs,ExactReferenceParity=true,
                ActualEconomicQueryOrder=true,EndToEndSpeedupCertified=false};
            capturedIndexes.Clear();capturedQueries=0;return report;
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
        var compact=new ExactClockIndex<ExactClockFixture>(records,selector,true,false);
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
        var cursor=new ExactClockIndex<ExactClockFixture>(records,selector,true,true);
        // Replay-like chronological sequence, including misses, repeats,
        // occasional backward movement and sparse jumps.
        var chronological=Enumerable.Range(0,n).SelectMany(i=>new[]{records[i].At,records[i].At+1}).ToArray();
        long[] mixed=chronological.Take(400_000).Concat(queries).Concat(chronological.Skip(400_000)).ToArray();
        double Measure(ExactClockIndex<ExactClockFixture> index,long[] trace,out decimal sum,out long allocated)
        {
            long start=GC.GetAllocatedBytesForCurrentThread();watch.Restart();sum=0m;
            foreach(long t in trace)sum+=index.At(t)?.Value??0m;
            double ms=watch.Elapsed.TotalMilliseconds;allocated=GC.GetAllocatedBytesForCurrentThread()-start;return ms;
        }
        var binaryOrdered=new ExactClockIndex<ExactClockFixture>(records,selector,true,false);
        double binaryMs=Measure(binaryOrdered,chronological,out var binarySum,out var binaryAlloc);
        double cursorMs=Measure(cursor,chronological,out var cursorSum,out var cursorAlloc);
        foreach(long t in mixed)
            if(!ReferenceEquals(old.At(t),cursor.At(t))||!ReferenceEquals(binaryOrdered.At(t),cursor.At(t)))
                throw new InvalidDataException("CHRONOLOGICAL_CURSOR_PARITY");
        var empty=new ExactClockIndex<ExactClockFixture>(Array.Empty<ExactClockFixture>(),selector,true,true);
        if(binarySum!=cursorSum||empty.At(0)!=null||empty.At(1)!=null||empty.At(-1)!=null||
            cursor.At(long.MaxValue)!=null||cursor.At(long.MinValue)!=null)
            throw new InvalidDataException("CHRONOLOGICAL_CURSOR_BOUNDARY_PARITY");
        Console.WriteLine("MXM_CHRONOLOGICAL_CLOCK_CURSOR_PARITY "+System.Text.Json.JsonSerializer.Serialize(new {
            Rows=n,SequentialQueries=chronological.Length,MixedParityQueries=mixed.Length,BinaryMilliseconds=binaryMs,
            CursorMilliseconds=cursorMs,BinaryQueryAllocatedBytes=binaryAlloc,CursorQueryAllocatedBytes=cursorAlloc,
            ExactReferenceParity=true}));
        Console.WriteLine("MXM_EXACT_CLOCK_INDEX_PARITY "+System.Text.Json.JsonSerializer.Serialize(new {
            Rows=n,Queries=queries.Length*2,OldBuildAllocatedBytes=oldBytes,CompactBuildAllocatedBytes=compactBytes,
            OldBuildMilliseconds=oldBuild,CompactBuildMilliseconds=compactBuild,OldQueryMilliseconds=oldQuery,
            CompactQueryMilliseconds=compactQuery,InputArrayReused=compact.ReusesInput,ExactParity=true}));
        return 0;
    }
}
