using Mxm.Core;

internal static class NativeClosedMarketContextChecks
{
    public static void Run(Action<bool, string> check)
    {
        foreach (var requirement in NativeClosedMarketContext.CoverageWindows)
        {
            long width = NativeClosedMarketContext.Duration(requirement.Timeframe);
            long boundary = 20_000L * width;
            long at = boundary + 15_000L;
            var rows = Enumerable.Range(-requirement.Count - 2, requirement.Count + 5).Select(index =>
                new NativeClosedMarketBar(boundary + index * width, boundary + (index + 1) * width,
                    100m, 102m, 99m, 101m, index + requirement.Count + 2)).ToArray();
            var platform = rows.Where(x => x.OpenAt <= boundary).ToArray();
            NativeBarWindow Replay(NativeClosedMarketBar[] history, long? witness)
                => NativeClosedMarketContext.History(requirement, at, witness, "ORIGINAL_TEST_BROKER_DATA", history);
            NativeBarWindow Platform(NativeClosedMarketBar[] bars, long decision, long? witness)
                => NativeClosedMarketContext.Platform(requirement, decision, witness, bars.Length,
                    index => bars[index].OpenAt, index => bars[index]);

            var historic = Replay(rows, boundary + 2);
            var cloud = Platform(platform, at, boundary + 2);
            check(historic.Ready && cloud.Ready && historic.Bars.Length == requirement.Count &&
                historic.Bars.SequenceEqual(cloud.Bars) && historic.ValuesSha256() == cloud.ValuesSha256(),
                "Replay and Cloud previous-bar values agree for all seven periods with the same market witness");
            check(historic.Bars[^1].CloseAt == boundary &&
                Replay(rows.Select(x => x.OpenAt >= boundary ? x with { High = 900m } : x).ToArray(), boundary + 2)
                    .ValuesSha256() == historic.ValuesSha256(),
                "ongoing and future price mutations cannot affect the decision prefix");
            check(Platform(platform[..^1], at, boundary + 2).Status == NativeBarStatus.LatestBarMissing,
                "the platform bar is ineligible until the collection publishes its successor");
            bool nativeAnchor = requirement.Timeframe is NativeBarTimeframe.H4 or NativeBarTimeframe.D1;
            check((nativeAnchor ? Replay(rows, boundary - 1).ExpectedCloseAt < boundary :
                    Replay(rows, boundary - 1).Status == NativeBarStatus.CloseUnobserved) &&
                Replay(rows, at + 1).Status == NativeBarStatus.CloseUnobserved,
                "nominal closure alone and a future quote are both insufficient");
            check(Replay(rows.Where(x => x.CloseAt != boundary).ToArray(), boundary + 2).Status == NativeBarStatus.LatestBarMissing,
                "an older bar cannot replace the expected last closed interval");
            check(Replay(rows.Where(x => x.CloseAt != boundary - width).ToArray(), boundary + 2).Status == NativeBarStatus.MissingInterval,
                "a gap within a full lookback is identified without padding the window");
            check(Replay(rows.Where(x => x.OpenAt >= boundary - (requirement.Count - 1) * width).ToArray(),
                boundary + 2).Status == NativeBarStatus.InsufficientHistory,
                "one missing warmup bar prevents ready");
            check(Replay(rows.Select(x => x.CloseAt == boundary ? x with { High = 98m } : x).ToArray(),
                boundary + 2).Status == NativeBarStatus.InvalidBar,
                "an impossible OHLC in a verified window is rejected");
            check(Platform(platform, boundary, boundary).ExpectedCloseAt == boundary - width,
                "at the exact boundary only independently witnessed earlier bars are eligible");
            if (nativeAnchor)
            {
                long shift = 3_600_000L;
                var shifted = rows.Select(bar => bar with { OpenAt = bar.OpenAt + shift, CloseAt = bar.CloseAt + shift }).ToArray();
                var source = NativeClosedMarketContext.History(requirement, at + shift, boundary + shift + 2,
                    "NATIVE_BROKER_BOUNDARY", shifted);
                var observed = Platform(shifted.Take(platform.Length).ToArray(), at + shift, boundary + shift + 2);
                check(source.Ready && source.ExpectedCloseAt == boundary + shift &&
                    source.ValuesSha256() == observed.ValuesSha256(),
                    "H4 and D1 use the broker's observed opening anchor");
            }
        }
        var roster=Enumerable.Range(0,13).Select(i=>"S"+i).ToArray();
        int cursor=0;
        var batch1=NativeClosedInformationalHistory.NextAcquisitionBatch(roster,8,ref cursor);
        var batch2=NativeClosedInformationalHistory.NextAcquisitionBatch(roster,8,ref cursor);
        check(batch1.Length==8&&batch2.Length==8&&batch1.Concat(batch2).Distinct().Count()==13&&cursor==3,
            "bounded informational acquisition rotates across every lane even without executable market quotes");
        check(NativeClosedInformationalHistory.NextAcquisitionBatch(Array.Empty<string>(),8,ref cursor).Length==0&&cursor==0,
            "empty informational roster resets cursor without stalling future acquisition");
        var inventory=Enumerable.Range(0,73).Select(i=>"I"+i.ToString("D2")).ToArray();
        var retained=inventory.Take(5).ToArray();
        long epoch=900000L,clock=127L*epoch;
        var rotation=Enumerable.Range(0,5).SelectMany(i=>NativeClosedInformationalHistory.InventoryWorkingSet(
            inventory,retained,clock+i*epoch,epoch,16)).Distinct(StringComparer.Ordinal).ToArray();
        check(rotation.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(inventory.Skip(5)),
            "native additional inventory rotation covers every name without spread or opening eligibility");
        var first=NativeClosedInformationalHistory.InventoryWorkingSet(inventory,retained,clock,epoch,16);
        check(first.Length==16&&first.SequenceEqual(NativeClosedInformationalHistory.InventoryWorkingSet(
            inventory.Reverse().Concat(inventory.Take(2)),retained,clock+epoch-1,epoch,16)),
            "inventory working set reconstructs from clock and exact roster independent of cursor or order");
        check(NativeClosedInformationalHistory.InventoryWorkingSet(retained,retained,clock,epoch,16).Length==0&&
            NativeClosedInformationalHistory.InventoryWorkingSet(inventory,retained,clock,epoch,100).Length==68,
            "residency budget is not a permanent instrument ceiling");
        var history=Enumerable.Range(0,5).Select(i=>new NativeClosedMarketBar(3600000L*(i+1),3600000L*(i+2),
            100m,101m,99m,100m,1)).ToArray();
        long observation=history[^1].OpenAt+1000L;
        var information=NativeClosedInformationalHistory.Read(observation,history.Length,i=>history[i].OpenAt,i=>history[i],10);
        var execution=NativeClosedMarketContext.Platform(new(NativeBarTimeframe.H1,3),observation,null,
            history.Length,i=>history[i].OpenAt,i=>history[i]);
        check(information.Length==4&&information[^1].CloseAt<observation&&!execution.Ready,
            "successor-witnessed closed informational OHLCV remains available with no executable quote witness");
        const long quarter=900000L;
        var intrahour=Enumerable.Range(0,9).Select(i=>new NativeClosedMarketBar((i+1)*quarter,(i+2)*quarter,
            100m,101m,99m,100m,1)).ToArray();
        var laneCache=new NativeInformationalLaneCache();int reads=0;
        NativeWitnessedBar[] ReadLane(long t,int count)=>laneCache.Read(t,count,i=>intrahour[i].OpenAt,
            i=>{reads++;return intrahour[i];},20);
        long quarterBoundary=intrahour[7].OpenAt;
        var before=ReadLane(quarterBoundary,8);int firstReads=reads;
        check(ReferenceEquals(before,ReadLane(quarterBoundary,8))&&reads==firstReads,"unchanged prefix does not reread OHLCV");
        var after=ReadLane(quarterBoundary+1,8);
        check(after.Length==before.Length+1&&after[^1].SuccessorAt==quarterBoundary,"intrahour M15 successor becomes eligible strictly after quarterBoundary");
        var cold=new NativeInformationalLaneCache().Read(quarterBoundary+1,8,i=>intrahour[i].OpenAt,i=>intrahour[i],20);
        check(after.SequenceEqual(cold),"warm M15 refresh matches cold reconstruction");
        check(ReadLane(quarterBoundary,8).SequenceEqual(before),"backward clock cannot retain future M15 successor");
        laneCache.Invalidate();intrahour[5]=intrahour[5] with{TickVolume=2};
        check(ReadLane(quarterBoundary+1,8).Any(x=>x.Bar.TickVolume==2),"history revision invalidates lane despite identical count and clock");
        var prefixShort=NativeClosedInformationalHistory.ReadWitnessed(quarterBoundary+1,8,i=>intrahour[i].OpenAt,i=>intrahour[i],3);
        var prefixLong=NativeClosedInformationalHistory.ReadWitnessed(quarterBoundary+1,intrahour.Length,i=>intrahour[i].OpenAt,i=>intrahour[i],3);
        check(prefixShort.SequenceEqual(prefixLong)&&prefixLong.Length==3,"future collection length cannot shorten the bounded causal history prefix");
        check(NativeClosedMarketContext.QuoteWitness(50_000, 45_000, 50_001, 30_000) is null &&
            NativeClosedMarketContext.QuoteWitness(50_000, 19_999, 49_000, 30_000) is null &&
            NativeClosedMarketContext.QuoteWitness(50_000, 48_000, 49_000, 30_000) == 49_000,
            "paired evidence requires both causal sides and a qualified maximum age");
        check(NativeClosedMarketContext.LatestClock(65_000, 30_000, 15_000) == 45_000 &&
            NativeClosedMarketContext.LatestClock(75_000, 30_000, 15_000) == 75_000,
            "a poll before the next offset still processes the last elapsed decision clock");
    }
}
