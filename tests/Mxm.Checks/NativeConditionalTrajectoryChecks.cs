using Mxm.Core;

internal static class NativeConditionalTrajectoryChecks
{
    internal static void Run(Action<bool,string> check)
    {
        NativeDecisionMarkTrajectoryChecks.Run(check);
        const long day=86_400_000L,hour=3_600_000L,at=10*day;
        var both=new NativeTrajectoryPath(new[]{2m},new[]{-2m},.1m);
        check(both.Touch(1,1m,1m)==NativeTrajectoryTouch.Ambiguous&&both.Touch(-1,1m,1m)==NativeTrajectoryTouch.Ambiguous,
            "OHLC both-hit path leaves order unresolved on either side");
        var first=new NativeTrajectoryPath(new[]{1.5m,1.8m},new[]{-.2m,-1.5m},0m);
        check(first.Touch(1,1m,1m)==NativeTrajectoryTouch.TargetFirst&&first.Touch(-1,1m,1m)==NativeTrajectoryTouch.StopFirst,
            "separate completed bars distinguish first hit without inventing intrabar ordering");
        var rows=Enumerable.Range(0,72).Select(i=>
        {
            decimal state=i%2==0?1m:-1m;
            long time=day+(i/12)*day+(i%12)*hour;
            return new NativeTrajectoryObservation(time,time+hour,new decimal?[]{state,null,null,null,null,null,null},
                state>0m?new(new[]{3m},new[]{-.3m},2m):new(new[]{.3m},new[]{-3m},-2m));
        }).ToArray();
        decimal?[] up={1m,null,null,null,null,null,null},down={-1m,null,null,null,null,null,null};
        var u=NativeConditionalTrajectory.Estimate(rows,up,at,0,true)!;
        var d=NativeConditionalTrajectory.Estimate(rows,down,at,0,true)!;
        var b=NativeConditionalTrajectory.Estimate(rows,up,at,0,false)!;
        check(u.Samples==b.Samples&&u.Weights.Sum()==1m&&d.Weights.Sum()==1m&&
            u.Mean(p=>p.Up)>b.Mean(p=>p.Up)&&u.Mean(p=>p.Down)<b.Mean(p=>p.Down)&&
            d.Mean(p=>p.Up)<b.Mean(p=>p.Up)&&d.Mean(p=>p.Down)>b.Mean(p=>p.Down),
            "conditional up and down amplitude distributions respond to current state on identical evidence");
        check(NativeConditionalTrajectory.Estimate(rows,up,at,7,true) is null&&
            NativeConditionalTrajectory.Estimate(rows,up,at,0,true,7) is null,
            "optional peer data never becomes fabricated full-mask support");
        var contaminated=rows.Append(new NativeTrajectoryObservation(at-hour,at,up,both));
        var again=NativeConditionalTrajectory.Estimate(contaminated,up,at,0,true)!;
        check(again.Weights.SequenceEqual(u.Weights)&&again.Paths.SequenceEqual(u.Paths)&&again.LatestAvailableAt<at,
            "unmatured and equal-clock outcomes cannot modify conditional distribution");
        var amb=new NativeTrajectoryDistribution(new[]{both},new[]{1m},1,1,1);
        var bounds=amb.BoundaryProxy(1,1.5m,.5m);
        check(bounds.Lower==-.5m&&bounds.Upper==1.5m&&amb.TouchProbabilities(1,1.5m,.5m)[(int)NativeTrajectoryTouch.Ambiguous]==1m,
            "ambiguous barrier proxy remains a bound instead of a fabricated expected fill");
        var bars=Enumerable.Range(0,150).Select(i=>
        {
            long close=day+(i+1)*hour;decimal open=100m+i*.01m;
            return new NativeClosedMarketBar(close-hour,close,open,open+.2m,open-.2m,open+.01m,100+i%7);
        }).ToArray();
        var local=new NativeSourceSeries("LOCAL",null,bars);
        var market=new NativeConditionalTrajectory.Market(local,new[]{local});
        long clock=bars[^2].CloseAt+1;
        var natural=market.Forecast(bars[^2].CloseAt,clock,1,0,true);
        check(natural is not null&&natural.LatestAvailableAt<clock&&
            market.Forecast(bars[^2].CloseAt,clock,1,7,true) is null,
            "unclassified local instrument remains eligible for natural support without invented peers");
        check(market.State(bars[^1].CloseAt,clock) is null&&market.State(bars[^2].CloseAt,bars[^2].CloseAt) is null,
            "state cannot include an unclosed or equal-clock bar");
        var modified=local with {Bars=bars.Select(x=>x.CloseAt>=clock?x with{High=999m}:x).ToArray()};
        var m2=new NativeConditionalTrajectory.Market(modified,new[]{modified});
        var unchanged=m2.Forecast(bars[^2].CloseAt,clock,1,0,true);
        check(unchanged is not null&&natural is not null&&unchanged.Weights.SequenceEqual(natural.Weights)&&
            unchanged.Mean(p=>p.Up)==natural.Mean(p=>p.Up),
            "precomputed history index cannot expose future path labels or features");
        var context=NativeTrajectoryGeometry.ClosedSeries(new[]{local},clock);
        var empirical=NativeTrajectoryGeometry.Target(context,"LOCAL",bars[^2].CloseAt,clock,1,NativeTrajectoryGeometry.Empirical);
        var conditional=NativeTrajectoryGeometry.Target(context,"LOCAL",bars[^2].CloseAt,clock,1,NativeTrajectoryGeometry.Conditional);
        var available=NativeTrajectoryGeometry.Target(context,"LOCAL",bars[^2].CloseAt,clock,1,NativeTrajectoryGeometry.Available);
        check(empirical>bars[^2].Close&&conditional>bars[^2].Close&&available>bars[^2].Close,
            "all registered trajectory geometry modes retain genuine local support without peers");
        check(NativeTrajectoryGeometry.Target(context,"LOCAL",bars[^2].CloseAt,clock+60_000L,1,NativeTrajectoryGeometry.Conditional)==conditional,
            "a later intrahour decision does not move the already fixed H1 forecast destination");
        check(NativeTrajectoryGeometry.Target(new[]{local},"LOCAL",bars[^2].CloseAt,clock,1,NativeTrajectoryGeometry.Conditional) is null,
            "trajectory geometry rejects context containing future bars before consulting cached forecasts");
        check(NativeTrajectoryGeometry.Target(context,"LOCAL",bars[^2].CloseAt,clock,-1,NativeTrajectoryGeometry.Conditional)<bars[^2].Close,
            "short destination uses down excursion rather than the long target");

    }
}
