using System.Text;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    public static int RunProtectionStorageParity()
    {
        Console.WriteLine("MXM_MAPPED_PROTECTION_PARITY "+System.Text.Json.JsonSerializer.Serialize(EerProtectionTape.StorageParity()));
        return 0;
    }
    sealed partial class EerProtectionTape(string directory):IDisposable
    {
        const long QuoteAgeMs=30_000L;
        record struct Tick(long At,long Raw);
        record struct Span(long Start,long End);
        record struct TickRange(long At,long Low,long High);

        // Replay-only immutable storage. Large sorted tick series move outside
        // the managed heap; file-backed pages are reclaimable by the OS.
        sealed class TickStore:IDisposable
        {
            readonly Tick[]? resident;
            readonly FileStream? file;
            readonly System.IO.MemoryMappedFiles.MemoryMappedFile? map;
            readonly System.IO.MemoryMappedFiles.MemoryMappedViewAccessor? view;
            public int Length {get;}
            public long ManagedBytes=>resident is null?0L:16L*Length;
            public long MappedBytes=>view is null?0L:16L*Length;
            public TickStore(List<Tick> ticks,bool mapped)
            {
                Length=ticks.Count;
                if(!mapped||Length==0){resident=ticks.ToArray();return;}
                string path=Path.Combine(Path.GetTempPath(),"mxm-protection-"+Guid.NewGuid().ToString("N")+".ticks");
                FileStream? opened=null;System.IO.MemoryMappedFiles.MemoryMappedFile? mapping=null;
                try
                {
                    opened=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,256*1024,FileOptions.DeleteOnClose);
                    using(var writer=new BinaryWriter(opened,Encoding.UTF8,true))
                        foreach(var tick in ticks){writer.Write(tick.At);writer.Write(tick.Raw);}
                    opened.Flush();
                    mapping=System.IO.MemoryMappedFiles.MemoryMappedFile.CreateFromFile(opened,null,0,
                        System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read,HandleInheritability.None,true);
                    view=mapping.CreateViewAccessor(0,16L*Length,System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read);
                    map=mapping;file=opened;
                }
                catch {mapping?.Dispose();opened?.Dispose();throw;}
            }
            public Tick this[int index]
            {
                get
                {
                    if((uint)index>=(uint)Length)throw new ArgumentOutOfRangeException(nameof(index));
                    if(resident is not null)return resident[index];
                    long offset=16L*index;return new(view!.ReadInt64(offset),view.ReadInt64(offset+8));
                }
            }
            public void Dispose(){view?.Dispose();map?.Dispose();file?.Dispose();}
        }

        sealed class SideTape(TickStore ticks,Span[] coverage,int sourceRecordCount=-1):IDisposable
        {
            // TickCount remains the original observation count for historical
            // reports. The compact valuation projection is NOT a tick-event
            // census and must never serve volume/intensity training.
            public int TickCount=>sourceRecordCount<0?ticks.Length:sourceRecordCount;
            public int ProjectedTickCount=>ticks.Length;
            public long ManagedTickBytes=>ticks.ManagedBytes;
            public long MappedTickBytes=>ticks.MappedBytes;
            public void Dispose()=>ticks.Dispose();
            int LowerBound(long first)
            {
                int lo=0,hi=ticks.Length;
                while(lo<hi)
                {
                    int mid=lo+(hi-lo)/2;
                    if(ticks[mid].At<first)lo=mid+1;
                    else hi=mid;
                }
                return lo;
            }

            public bool Covers(long from,long through)
            {
                if(through<from)return true;
                int lo=0,hi=coverage.Length;
                while(lo<hi)
                {
                    int mid=lo+(hi-lo)/2;
                    if(coverage[mid].End<from)lo=mid+1;
                    else hi=mid;
                }
                return lo<coverage.Length && coverage[lo].Start<=from && coverage[lo].End>=through;
            }

            public object ValuationSideEvidence(long at)
            {
                int i=LowerBound(at+1)-1;
                if(i<0)return new{LastObservationAt=(long?)null,AgeMs=(long?)null,CompleteThroughClock=false,
                    DistinctLatestValues=0,FreshSupported=false,CoveredWithinExistingValuationAge=false};
                long stamp=ticks[i].At,age=at-stamp;
                int distinct=1;
                for(int j=i-1;j>=0&&ticks[j].At==stamp;j--)if(ticks[j].Raw!=ticks[j+1].Raw)distinct++;
                bool covered=Covers(stamp,at);
                return new{LastObservationAt=(long?)stamp,AgeMs=(long?)age,CompleteThroughClock=covered,
                    DistinctLatestValues=distinct,FreshSupported=covered&&age<=QuoteAgeMs&&distinct==1,
                    CoveredWithinExistingValuationAge=covered&&age<=7_200_000L&&distinct==1};
            }
            public bool ContradictsPrefix(NativeHistoricalFundingPrefix p,long at)
            {
                int i=LowerBound(at+1)-1;
                if(i<0||ticks[i].At<p.At)return false;
                if(ticks[i].At>p.At)return true;
                for(;i>=0&&ticks[i].At==p.At;i--)
                    if(ticks[i].Raw/100000m!=p.Price)return true;
                return false;
            }
            public Tick? QuoteAt(long at,long maximumAge=QuoteAgeMs)=>InspectQuoteAt(at,maximumAge,out _);
            public Tick? InspectQuoteAt(long at,long maximumAge,out bool conflict)
            {
                conflict=false;
                int i=LowerBound(at+1)-1;
                if(i<0 || at-ticks[i].At>maximumAge || !Covers(ticks[i].At,at))return null;
                var latest=ticks[i];
                while(--i>=0 && ticks[i].At==latest.At)
                    if(ticks[i].Raw!=latest.Raw){conflict=true;return null;}
                return latest;
            }

            public IEnumerable<TickRange> Events(long from,long through)
            {
                int i=LowerBound(from);
                while(i<ticks.Length && ticks[i].At<=through)
                {
                    var first=ticks[i++];
                    long lo=first.Raw,hi=first.Raw;
                    while(i<ticks.Length && ticks[i].At==first.At)
                    {
                        lo=Math.Min(lo,ticks[i].Raw);
                        hi=Math.Max(hi,ticks[i++].Raw);
                    }
                    yield return new TickRange(first.At,lo,hi);
                }
            }
        }

        // Equality of (time, raw) is only equality of a quote value. Keep
        // all distinct prices at a timestamp, including conflicting quotes.
        // No order at equal timestamps is inferred, and original source
        // files, multiplicities and provenance remain unchanged.
        static void CompactValuationProjection(List<Tick> ticks)
        {
            ticks.Sort((a,b)=>a.At!=b.At?a.At.CompareTo(b.At):a.Raw.CompareTo(b.Raw));
            int write=0;
            for(int read=0;read<ticks.Count;read++)
                if(write==0||ticks[read]!=ticks[write-1])ticks[write++]=ticks[read];
            if(write<ticks.Count)ticks.RemoveRange(write,ticks.Count-write);
            ticks.TrimExcess();
        }
        readonly Dictionary<(string Symbol,bool Bid),SideTape> sides=new();
        public object StorageFootprint()=>new {Sides=sides.Count,Ticks=sides.Values.Sum(x=>(long)x.TickCount),
            ProjectedTicks=sides.Values.Sum(x=>(long)x.ProjectedTickCount),
            ValuationProjectionOnly=true,ManagedTickBytes=sides.Values.Sum(x=>x.ManagedTickBytes),MappedTickBytes=sides.Values.Sum(x=>x.MappedTickBytes)};
        public void Dispose(){foreach(var side in sides.Values)side.Dispose();sides.Clear();}
        public static object StorageParity()
        {
            var ticks=new List<Tick>(500_000);
            for(int i=0;i<500_000;i++)ticks.Add(new(1_000L+i/2*20L,100_000L+(i%17==0?1:0)));
            var coverage=new[]{new Span(1_000L,1_000L+2_000_000L),new Span(2_001_040L,6_001_000L)};
            using var plain=new SideTape(new TickStore(ticks,false),coverage);
            using var mapped=new SideTape(new TickStore(ticks,true),coverage);
            var projection=new List<Tick>(ticks);
            CompactValuationProjection(projection);
            using var compact=new SideTape(new TickStore(projection,true),coverage,ticks.Count);
            long compared=0;
            for(long at=1_000;at<=5_100_000;at+=137)
            {
                var old=plain.InspectQuoteAt(at,QuoteAgeMs,out bool oldConflict);
                var projected=compact.InspectQuoteAt(at,QuoteAgeMs,out bool newConflict);
                if(old!=projected||oldConflict!=newConflict||old!=mapped.QuoteAt(at)||
                    plain.Covers(at-100,at)!=mapped.Covers(at-100,at)||plain.Covers(at-100,at)!=compact.Covers(at-100,at)||
                    !plain.Events(at-100,at+100).SequenceEqual(mapped.Events(at-100,at+100))||
                    !plain.Events(at-100,at+100).SequenceEqual(compact.Events(at-100,at+100)))
                    throw new InvalidDataException("MAPPED_PROTECTION_PARITY");
                compared++;
            }
            return new {Ticks=ticks.Count,ComparedQueries=compared,PlainManagedBytes=plain.ManagedTickBytes,
                MappedManagedBytes=mapped.ManagedTickBytes,MappedFileBytes=mapped.MappedTickBytes,
                ProjectedTicks=compact.ProjectedTickCount,ProjectedMappedBytes=compact.MappedTickBytes,
                OriginalMultiplicitiesNotCertifiedAsDuplicates=true,ExactParity=true};
        }

        // Returns false when the lane file was never collected. An absent file is
        // NOT provider unavailability and NOT zero data: callers record it as an
        // explicit UNCOLLECTED_LANE provenance state (PR-5, code-only).
        static bool ReadPairs(string path,Action<long,long> read)
        {
            if(!File.Exists(path))return false;
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,256*1024,FileOptions.SequentialScan);
            if(file.Length%16!=0)throw new InvalidDataException("EER_PROTECTION_TAPE_RECORD_LENGTH");
            using var reader=new BinaryReader(file);
            for(long i=0;i<file.Length;i+=16)read(reader.ReadInt64(),reader.ReadInt64());
            return true;
        }

        // MAI-3 B4: lane provenance is computed per clock from the loaded side
        // (actual tick records and coverage spans), never from file existence
        // alone. None of these states is provider unavailability: that can only
        // be proven by an attempted collection receipt, which this code never has.
        public const string UncollectedLaneState="UNCOLLECTED_LANE";
        public const string PartialUncollectedLaneState="PARTIAL_UNCOLLECTED_LANE";
        public const string EmptyLaneFileState="EMPTY_LANE_FILE";
        public const string OutOfCoverageState="OUT_OF_COVERAGE";
        public const string OneSideMissingState="ONE_SIDE_MISSING";
        public const string CollectedCoveredState="COLLECTED_COVERED";
        static readonly string[] ProtectionLanes={"full-session","eer1"};
        // Severity order used to combine two sides that are both uncovered.
        static readonly string[] SideStateSeverity={UncollectedLaneState,EmptyLaneFileState,OutOfCoverageState,
            PartialUncollectedLaneState,CollectedCoveredState};
        public sealed record LaneLoad(string Symbol,string Side,string[] CollectedLanes,string[] UncollectedLanes,
            int SourceTicks,int CoverageSpans);
        public sealed record SideClockProvenance(string Side,string State,bool CoveredAtClock,string[] CollectedLanes,
            string[] UncollectedLanes,int SourceTicks,int CoverageSpans);
        public sealed record ClockLaneProvenance(string Symbol,long At,string State,SideClockProvenance Bid,
            SideClockProvenance Ask,bool ProviderUnavailabilityProven);
        readonly Dictionary<(string Symbol,bool Bid),LaneLoad> loads=new();
        static bool Covered(string state)=>state is CollectedCoveredState or PartialUncollectedLaneState;
        public SideClockProvenance SideProvenanceAt(string symbol,bool bid,long at)
        {
            var side=Side(symbol,bid);var load=loads[(symbol,bid)];
            bool covered=side.Covers(at,at);
            string state=load.CollectedLanes.Length==0?UncollectedLaneState:
                load.SourceTicks==0?EmptyLaneFileState:
                !covered?OutOfCoverageState:
                load.UncollectedLanes.Length>0?PartialUncollectedLaneState:CollectedCoveredState;
            return new(load.Side,state,covered,load.CollectedLanes,load.UncollectedLanes,load.SourceTicks,load.CoverageSpans);
        }
        public ClockLaneProvenance ProvenanceAt(string symbol,long at)
        {
            var b=SideProvenanceAt(symbol,true,at);var a=SideProvenanceAt(symbol,false,at);
            string state=b.State==a.State?b.State:
                Covered(b.State)!=Covered(a.State)?OneSideMissingState:
                SideStateSeverity[Math.Min(Array.IndexOf(SideStateSeverity,b.State),Array.IndexOf(SideStateSeverity,a.State))];
            return new(symbol,at,state,b,a,false);
        }
        // Drops cached sides and their load provenance so files collected after the
        // first query are re-read; the next query recomputes from actual content.
        public void InvalidateLanes(string symbol)
        {
            foreach(bool bid in new[]{true,false})
            {
                if(sides.Remove((symbol,bid),out var side))side.Dispose();
                loads.Remove((symbol,bid));
            }
        }

        SideTape Side(string symbol,bool bid)
        {
            var key=(symbol,bid);
            if(sides.TryGetValue(key,out var existing))return existing;
            string prefix=GeneralSha(Encoding.UTF8.GetBytes(symbol))+(bid?"-bid-":"-ask-");
            var ticks=new List<Tick>();
            var spans=new List<Span>();
            var collected=new List<string>();var uncollected=new List<string>();
            foreach(var lane in ProtectionLanes)
            {
                string file=Path.Combine(directory,prefix+lane);
                bool tickFile=ReadPairs(file+".ticks",(at,raw)=>
                {
                    if(at<=0 || raw<=0)throw new InvalidDataException("EER_PROTECTION_TICK");
                    ticks.Add(new Tick(at,raw));
                });
                bool coverageFile=ReadPairs(file+".coverage",(from,to)=>
                {
                    if(from<=0 || to<from)throw new InvalidDataException("EER_PROTECTION_COVERAGE");
                    spans.Add(new Span(from,to));
                });
                (tickFile||coverageFile?collected:uncollected).Add(lane);
            }
            loads[key]=new(symbol,bid?"BID":"ASK",collected.ToArray(),uncollected.ToArray(),ticks.Count,spans.Count);
            var merged=new List<Span>();
            foreach(var span in spans.OrderBy(x=>x.Start))
            {
                if(merged.Count==0 || span.Start>merged[^1].End+1)merged.Add(span);
                else if(span.End>merged[^1].End)merged[^1]=merged[^1] with {End=span.End};
            }
            int sourceCount=ticks.Count;
            CompactValuationProjection(ticks);
            bool mapped=Environment.GetEnvironmentVariable("MXM_ECONOMIC_MAPPED_PROTECTION")=="1"&&ticks.Count>=250_000;
            var result=new SideTape(new TickStore(ticks,mapped),merged.ToArray(),sourceCount);
            sides.Add(key,result);
            return result;
        }

        public SourceQuote? QuoteAt(string symbol,long at)
        {
            if(Side(symbol,true).QuoteAt(at) is not { } bid || Side(symbol,false).QuoteAt(at) is not { } ask || ask.Raw<bid.Raw)
                return null;
            return new(at,bid.At,ask.At,bid.Raw/100_000m,ask.Raw/100_000m,null!);
        }

        public IEnumerable<long> ObservedQuoteClocks(string symbol,long from,long through)
            =>Side(symbol,true).Events(from,through).Select(x=>x.At)
                .Concat(Side(symbol,false).Events(from,through).Select(x=>x.At)).Distinct().OrderBy(x=>x);

        public object? ObservedTradeStop(string symbol,int side,decimal stop,long openedAt,long from,long through)
        {
            var tape=Side(symbol,side>0);
            var touch=tape.Events(from,through).FirstOrDefault(x=>NativeExecutableEconomics.TradeStopReached(
                side,(side>0?x.Low:x.High)/100000m,stop));
            return touch.At==0?null:new{At=touch.At,Minimum=touch.Low/100000m,Maximum=touch.High/100000m,
                CompleteSinceOriginalFill=tape.Covers(openedAt+1,touch.At)};
        }

        public bool ContradictsPrefix(string symbol,bool bid,NativeHistoricalFundingPrefix prefix,long at)
            =>Side(symbol,bid).ContradictsPrefix(prefix,at);
        public NativeHistoricalFundingPrefix? LatestPrefix(string symbol,bool bid,long at)=>InspectPrefix(symbol,bid,at,345600000L,out _);
        public NativeHistoricalFundingPrefix? InspectPrefix(string symbol,bool bid,long at,long maxAge,out bool conflict)
        {
            var point=Side(symbol,bid).InspectQuoteAt(at,maxAge,out conflict);
            return point is { } p?new("AUTHENTIC_LATEST_PREFIX",p.At,at,p.At,p.Raw/100000m,true,true):null;
        }

        public object AuditWitness(HistoricalStopWitness witness)
        {
            if(witness.Side is not (1 or -1) || witness.StopDistance<=0m ||
                witness.OriginalFillAt>=witness.OriginalCloseAt || QuoteAt(witness.Symbol,witness.OriginalFillAt) is not { } entry)
                throw new InvalidDataException("EER_ORIGINAL_STOP_ENTRY_QUOTE_REQUIRED");
            decimal stop=(witness.Side>0?entry.Ask:entry.Bid)-witness.Side*witness.StopDistance;
            var tradeSide=Side(witness.Symbol,witness.Side>0);
            var first=tradeSide.Events(witness.OriginalFillAt+1,witness.OriginalCloseAt)
                .FirstOrDefault(t=>NativeExecutableEconomics.TradeStopReached(witness.Side,
                    (witness.Side>0?t.Low:t.High)/100_000m,stop));
            if(first.At!=witness.FirstTradeTouchAt || !tradeSide.Covers(witness.OriginalFillAt+1,witness.OriginalCloseAt))
                throw new InvalidDataException("EER_ORIGINAL_STOP_TRIGGER_MISMATCH");
            return new {witness.Symbol,witness.Side,witness.OriginalFillAt,witness.OriginalCloseAt,
                ObservedTriggerAt=first.At,EarlierByMilliseconds=witness.OriginalCloseAt-first.At,
                TriggerQuoteSide=witness.Side>0?"BID":"ASK",TriggerMethod="Trade",ModeledFillAtOriginalStopWitness=false};
        }

        public Ucp1ProtectionObservation GridCoverage(NativeUnifiedPortfolioEngine book,long at)
            =>new(false,Array.Empty<Ucp1StopTouch>(),Array.Empty<Ucp1StopQuote>(),
                book.ProtectionWatches().Where(w=>!Side(w.Symbol,w.Side>0).Covers(w.OpenedAt+1,at))
                    .Select(w=>w.PositionId).ToArray());

        public void Between(NativeUnifiedPortfolioEngine book,long through,EerEvidence source,
            Dictionary<string,EerStream> markets,string scenario,decimal stress)
        {
            while(book.LastObservationAt>0 && book.LastObservationAt<through)
            {
                var watches=book.ProtectionWatches();
                var orders=book.IntentWatches();
                long at=long.MaxValue;
                var touches=new List<Ucp1StopTouch>();
                var fills=new List<Ucp1StopQuote>();
                var executions=new List<Ucp1IntentWatch>();
                var marks=new Dictionary<(string,long),Ucp1MarketFrame?>();
                var entryMarks=new Dictionary<(string,long),Ucp1MarketFrame>();
                Ucp1MarketFrame? Mark(string name,long clock)
                {
                    var key=(name,clock);
                    if(!marks.TryGetValue(key,out var mark))
                        marks.Add(key,mark=source.ProtectionMark(this,markets[name].Source,clock,stress));
                    return mark;
                }

                void Select(long clock)
                {
                    if(clock==at)return;
                    at=clock;
                    touches.Clear();
                    fills.Clear();
                    executions.Clear();
                }

                foreach(var watch in watches)
                {
                    long from=Math.Max(book.LastObservationAt+1,watch.FillNotBefore??watch.OpenedAt+1);
                    var side=Side(watch.Symbol,watch.Side>0);
                    foreach(var tick in side.Events(from,Math.Min(through,at)))
                    {
                        if(watch.TriggerAt is long trigger)
                        {
                            if(tick.Low!=tick.High || Mark(watch.Symbol,tick.At) is not { } mark ||
                                NativeExecutableEconomics.ExitPrice(watch.Side>0?mark.Quote.Bid:mark.Quote.Ask,
                                    watch.Side,mark.SlippagePerSideQuote)<=0m)continue;
                            Select(tick.At);
                            fills.Add(new(watch.PositionId,side.Covers(trigger,tick.At)));
                        }
                        else
                        {
                            decimal far=(watch.Side>0?tick.Low:tick.High)/100_000m;
                            if(!NativeExecutableEconomics.TradeStopReached(watch.Side,far,watch.Stop))continue;
                            Select(tick.At);
                            touches.Add(new(watch.PositionId,tick.Low/100_000m,tick.High/100_000m,
                                side.Covers(watch.OpenedAt+1,tick.At)));
                        }
                        break;
                    }
                }
                foreach(var order in orders)
                {
                    long from=book.NextResearchEngineAvailability(Math.Max(book.LastObservationAt+1,order.FillNotBefore));
                    long until=Math.Min(Math.Min(through,at),order.ExpiresAfter);
                    foreach(var tick in Side(order.Symbol,!order.Buy).Events(from,until))
                    {
                        if(book.NextResearchEngineAvailability(tick.At)!=tick.At||tick.Low!=tick.High||Mark(order.Symbol,tick.At) is null)continue;
                        if(order.Opening)
                        {
                            var quote=source.IntentEntryMark(this,markets[order.Symbol],tick.At,scenario,stress);
                            if(quote is null)continue;
                            entryMarks[(order.Symbol,tick.At)]=quote;
                        }
                        Select(tick.At);
                        executions.Add(order);
                        break;
                    }
                }
                if(at==long.MaxValue)return;
                var opening=executions.Where(x=>x.Opening).Select(x=>x.Symbol).ToHashSet(StringComparer.Ordinal);
                var frames=watches.Select(w=>w.Symbol).Concat(orders.Select(o=>o.Symbol)).Distinct(StringComparer.Ordinal)
                    .Select(n=>opening.Contains(n)?entryMarks[(n,at)]:Mark(n,at))
                    .OfType<Ucp1MarketFrame>().ToArray();
                var executable=executions.Select(o=>o.PositionId).ToArray();
                source.Advance(book,new Ucp1Frame(at,frames)
                {
                    Protection=new(true,touches.ToArray(),fills.ToArray(),Array.Empty<string>())
                    {ExecutableIntentIds=executable.Length>0?executable:null}
                },markets,scenario,stress);
            }
        }
    }
}
