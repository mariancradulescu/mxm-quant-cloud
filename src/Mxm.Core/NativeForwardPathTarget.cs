namespace Mxm.Core;

// A bar-resolution price path, never a fill or a monetary outcome.
// The entry reference is the first strictly subsequent bar's open.
internal static class NativeForwardPathTarget
{
    internal sealed record Path(long StartAt,long EndAt,decimal CloseMoveBps,decimal UpBps,decimal DownBps,decimal RangeBps)
    {
        internal int Direction=>Math.Sign(CloseMoveBps);
    }

    internal static Path? Describe(NativeClosedMarketBar[] bars,long width)
    {
        if(width<=0||bars.Length==0||bars.Any(b=>b.OpenAt<0||b.CloseAt-b.OpenAt!=width||
            b.Low<=0m||b.Low>Math.Min(b.Open,b.Close)||b.High<Math.Max(b.Open,b.Close))||
            bars.Zip(bars.Skip(1),(a,b)=>a.CloseAt==b.OpenAt).Any(ok=>!ok))return null;
        decimal entry=bars[0].Open,hi=bars.Max(b=>b.High),lo=bars.Min(b=>b.Low);
        return new(bars[0].OpenAt,bars[^1].CloseAt,10_000m*(bars[^1].Close-entry)/entry,
            10_000m*(hi-entry)/entry,10_000m*(entry-lo)/entry,10_000m*(hi-lo)/entry);
    }

    internal static (Path Path,int Expansion)? Subsequent(NativeClosedMarketBar[] future,Path reference,long at,long width)
    {
        var path=Describe(future,width);
        if(reference.EndAt>=at||path is null||path.StartAt<at||
            path.EndAt-path.StartAt!=reference.EndAt-reference.StartAt)return null;
        return (path,Math.Sign(path.RangeBps-reference.RangeBps));
    }

    // Reuse the joint-cell probability container without interpreting the
    // path's realized direction as an M15 shape or its range as H1 expansion.
    internal static NativeRegimeTransitionState Category(Path path,int expansion)
        =>new(0,path.Direction,expansion,null);

    internal static NativeForwardRegimeForecast.Forecast Point(NativeRegimeTransitionState state,long at)
        =>new(0,0,0m,at-1,Enumerable.Range(0,21).Select(i=>
            new NativeForwardRegimeForecast.Cell(i/3-3,i%3-1,
                i/3-3==state.Fast&&i%3-1==state.RangeShift?1m:0m)).ToArray());
}
